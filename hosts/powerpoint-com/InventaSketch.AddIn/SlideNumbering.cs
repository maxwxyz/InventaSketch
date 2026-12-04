using System;
using System.Collections.Generic;
using System.Linq;
using InventaSketch.AddIn.OnSlide;
using InventaSketch.Core;
using InventaSketch.Engine;
using InventaSketch.Modules.Patent;
using PowerPoint = Microsoft.Office.Interop.PowerPoint;

namespace InventaSketch.AddIn
{
    /// <summary>
    /// The engine's page commands (<see cref="PageActions"/>: "Number all parts ▸ 10, 20, 30 … / 1, 2, 3 …") on a slide,
    /// without a selected element ("More" menu, and the same menu of a numeral). The slide's units form one page; the
    /// numerals of the other slides are passed to the engine (<see cref="OtherPage"/>), so new numerals continue after them
    /// and a part identical to one numbered on another slide takes over its numeral. Parts that get a numeral are redrawn in
    /// their units, every new numeral becomes a unit of its own (it moves on its own and follows its part, like a numeral
    /// placed by hand), one undo step.
    /// </summary>
    internal static class SlideNumbering
    {
        internal static readonly I18nText CopyNotice = new(
            "Several shapes share an element ID. Select the copied shape individually so it gets its own ID, then number the parts again.",
            "Mehrere Formen haben dieselbe Element-ID. Wählen Sie die kopierte Form einzeln aus, damit sie eine eigene ID erhält. Starten Sie die Nummerierung dann erneut.");

        internal static bool HasCopies(IEnumerable<SketchUnit> units)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            return units.SelectMany(u => u.Objects).Any(o => !seen.Add(o.Id));
        }

        internal sealed record PhysicalPage(SketchDocument Doc, IReadOnlyDictionary<string, (SketchUnit Unit, string OriginalId)> Owners,
            IReadOnlyCollection<string> AmbiguousIds);

        /// <summary>A read-only model for checking the slide. Each physical shape contributes its own objects even before
        /// PowerPoint's native copy gets new model IDs. References within a copied group follow its own targets.</summary>
        internal static PhysicalPage Inspect(IReadOnlyList<SketchUnit> units)
        {
            var owners = new Dictionary<string, (SketchUnit, string)>(StringComparer.Ordinal);
            var models = new List<SketchUnit>();
            var ambiguous = new HashSet<string>(units.SelectMany(u => u.Objects).GroupBy(o => o.Id)
                .Where(g => g.Skip(1).Any()).Select(g => g.Key), StringComparer.Ordinal);
            foreach (var unit in units)
            {
                // Neither twin claims the shared public ID. A lead from a third shape cannot identify its physical target.
                var map = unit.Objects.Where(o => ambiguous.Contains(o.Id)).ToDictionary(o => o.Id, _ => Ids.New("o"), StringComparer.Ordinal);
                string Id(string old) => map.TryGetValue(old, out var replacement) ? replacement : old;
                var groups = unit.Objects.Where(o => map.ContainsKey(o.Id) && o.GroupId is not null)
                    .Select(o => o.GroupId!).Distinct().ToDictionary(g => g, _ => Ids.New("g"));
                var objects = new List<SketchObject>();
                foreach (var original in unit.Objects)
                {
                    var o = original;
                    if (map.Count != 0)
                    {
                        o = o with { Id = Id(o.Id),
                            GroupId = o.GroupId is not null && groups.TryGetValue(o.GroupId, out var group) ? group : o.GroupId,
                            Attach = o.Attach?.Select(a => a is null ? null : a with { ObjectId = Id(a.ObjectId) }).ToArray(),
                            Released = o.Released?.Select(Id).ToArray() };
                        if (o.Type == Characteristics.ChartTypeId && Characteristics.TryParseLink(Characteristics.LinkOf(o), out var source, out var set) && map.ContainsKey(source))
                            o = o.WithParam(Characteristics.LinkParam, Characteristics.Link(Id(source), set));
                    }
                    owners.Add(o.Id, (unit, original.Id));
                    objects.Add(o);
                }
                if (map.Count == 0) models.Add(unit);
                else
                {
                    var doc = unit.Doc with { Objects = objects.ToDictionary(o => o.Id),
                        Pages = unit.Doc.Pages.Select(p => p with { Order = p.Order.Select(Id).ToArray() }).ToArray() };
                    models.Add(new SketchUnit(unit.Shape, unit.Id, doc, unit.BoundsPt));
                }
            }
            return new PhysicalPage(SketchUnits.Combined(models), owners, ambiguous);
        }

        /// <summary>The slide as one page for the page commands: every unit's objects (slide size) with the units' reference lists.</summary>
        public static SketchDocument SlideDoc(PowerPoint.Slide slide, IReadOnlyList<SketchUnit> units)
        {
            var doc = SketchUnits.Combined(units);
            try
            {
                var setup = ((PowerPoint.Presentation)slide.Parent).PageSetup;
                var size = new Size2(setup.SlideWidth / Geo.PtPerMm, setup.SlideHeight / Geo.PtPerMm);
                doc = doc with { Pages = doc.Pages.Select((p, i) => i == 0 ? p with { Size = size } : p).ToList() };
            }
            catch (Exception ex)
            {
                Log.Error("Number all parts: slide size", ex);
            }
            return doc;
        }

        /// <summary>
        /// The numerals of the other slides of the presentation with InventaSketch elements (labels: slide numbers); empty
        /// when they cannot be read (the slide alone still numbers correctly, only the continuation is lost).
        /// </summary>
        public static IReadOnlyList<OtherPage> OtherSlides(PowerPoint.Slide slide)
        {
            var list = new List<OtherPage>();
            try
            {
                foreach (PowerPoint.Slide other in ((PowerPoint.Presentation)slide.Parent).Slides)
                {
                    if (other.SlideID == slide.SlideID) continue;
                    var units = SketchUnits.All(other);
                    if (units.Count == 0) continue;
                    if (Of(other.SlideIndex, units) is { } page) list.Add(page);
                }
            }
            catch (Exception ex)
            {
                Log.Error("Number all parts: other slides", ex);
            }
            return list;
        }

        /// <summary>The numerals of slide <paramref name="slideIndex"/> (its units) as another page; null without any.</summary>
        internal static OtherPage? Of(int slideIndex, IReadOnlyList<SketchUnit> units)
        {
            var page = OtherPage.Of(slideIndex.ToString(System.Globalization.CultureInfo.InvariantCulture), Inspect(units).Doc);
            return page.Numerals.Count > 0 ? page : null;
        }

        /// <summary>The page commands of the slide (empty without parts); whether they apply depends on this slide only.</summary>
        public static IReadOnlyList<PageCommand> Commands(Registry registry, PowerPoint.Slide slide, out bool ambiguous)
        {
            var units = SketchUnits.All(slide);
            ambiguous = HasCopies(units);
            if (units.Count == 0 || ambiguous) return Array.Empty<PageCommand>();
            var doc = SlideDoc(slide, units);
            return PageActions.For(registry, doc, doc.Pages[0].Id);
        }

        /// <summary>
        /// Runs page command <paramref name="actionId"/> on the slide in one undo step. Returns the number of new numerals
        /// (0: nothing to do).
        /// </summary>
        public static int Run(PowerPoint.Application app, Registry registry, Lang lang, PowerPoint.Slide slide, string actionId)
        {
            var units = SketchUnits.All(slide);
            if (units.Count == 0) return 0;
            if (HasCopies(units)) throw new InvalidOperationException(CopyNotice.Get(lang));
            var doc = SlideDoc(slide, units);
            var ran = PageActions.Run(registry, doc, doc.Pages[0].Id, actionId, lang, OtherSlides(slide));
            if (ReferenceEquals(ran, doc)) return 0;
            var (changed, added) = Split(doc, ran, units, lang);
            if (changed.Count == 0 && added.Count == 0) return 0;
            app.StartNewUndoEntry();
            var before = new List<SketchDocument>();
            var after = new List<SketchDocument>();
            // The parts first (their numeral is part of the model, the parts list shows it), then the numerals that point at them.
            foreach (var (unit, ids) in changed)
            {
                var next = Edits.Update(unit.Doc, ids, o => ran.Get(o.Id) ?? o);
                SketchUnits.Replace(slide, unit, next, registry, lang);
                before.Add(unit.Doc);
                after.Add(next);
            }
            foreach (var numeral in added)
                SketchUnits.Draw(slide, registry, NumeralUnit(units, ran, numeral), lang);
            // Parts lists and other dependents on the slide follow the new numerals of the parts.
            SketchUnits.RedrawDependents(slide, registry, lang, before, after);
            Log.Info($"Number all parts ({actionId}): {added.Count} numeral(s), {changed.Count} unit(s) redrawn");
            return added.Count;
        }

        /// <summary>
        /// What a page command changed: each modified object has exactly one physical unit. A new number's attachment can
        /// only store a model ID, so ambiguous native copies must acquire unique IDs before writing any results.
        /// </summary>
        internal static (List<(SketchUnit Unit, List<string> Ids)> Changed, List<SketchObject> Added) Split(SketchDocument before, SketchDocument after, IReadOnlyList<SketchUnit> units, Lang lang = Lang.En)
        {
            if (HasCopies(units)) throw new InvalidOperationException(CopyNotice.Get(lang));
            var changed = new List<(SketchUnit, List<string>)>();
            foreach (var unit in units)
            {
                var ids = unit.Doc.Objects.Keys.Where(k => after.Get(k) is { } a && before.Get(k) is { } b && !ReferenceEquals(a, b) && !Equals(a, b)).ToList();
                if (ids.Count > 0) changed.Add((unit, ids));
            }
            var page = after.Pages[0];
            var added = after.ObjectsOn(page).Where(o => !before.Objects.ContainsKey(o.Id)).ToList();
            return (changed, added);
        }

        /// <summary>A unit model for one new numeral: the slide's settings and the numeral's reference entry.</summary>
        private static SketchDocument NumeralUnit(IReadOnlyList<SketchUnit> units, SketchDocument ran, SketchObject numeral)
        {
            var doc = SketchDocument.Create(ran.Pages[0].Size) with { Settings = units.Count > 0 ? units[0].Doc.Settings : ran.Settings };
            doc = Edits.Add(doc, doc.Pages[0].Id, numeral);
            var key = ReferenceNumerals.NumeralOf(numeral);
            if (key is not null && ran.References.TryGetValue(key, out var entry)) doc = Edits.SetReference(doc, entry.Numeral, entry.Label);
            return doc;
        }
    }
}
