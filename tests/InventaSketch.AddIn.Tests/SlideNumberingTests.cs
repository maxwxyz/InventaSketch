using System;
using System.IO;
using System.Linq;
using InventaSketch.AddIn.OnSlide;
using InventaSketch.Core;
using InventaSketch.Engine;
using InventaSketch.Modules.Patent;
using PowerPoint = Microsoft.Office.Interop.PowerPoint;
using Xunit;
using static InventaSketch.AddIn.Tests.NumberingFixture;

namespace InventaSketch.AddIn.Tests
{
    internal static class NumberingFixture
    {
        internal static readonly Registry Reg = ModuleCatalog.CreateDefault();

        internal static SketchObject Part(double x, double y)
        {
            var item = Reg.Library.First(i => PartsList.IsPart(Reg, Reg.Create(i, new Vec2(0, 0))));
            return Reg.Create(item, new Vec2(x, y));
        }

        internal static SketchUnit Unit(params SketchObject[] objects)
        {
            var doc = SketchDocument.Create(PageSizes.Slide16x9);
            doc = Edits.Add(doc, doc.Pages[0].Id, objects);
            // The shape is not needed for the model logic.
            return new SketchUnit(null!, Ids.New("u"), doc, default);
        }
    }

    /// <summary>"Number all parts" of a slide without a selection ("More" menu): the slide model and how the result splits into units.</summary>
    [Collection("Ribbon cache")]
    public class SlideNumberingTests
    {
        [Theory]
        [InlineData(Lang.En)]
        [InlineData(Lang.De)]
        public void NumberingRejectsDuplicateSemanticTargetsBeforeChangingEitherUnit(Lang lang)
        {
            var part = Part(45, 60);
            var first = Unit(part);
            var copy = Unit(part with { Transform = new Transform(120, 60) });
            var units = new[] { first, copy };
            var doc = SketchUnits.Combined(units);
            var planned = PageActions.Run(Reg, doc, doc.Pages[0].Id, PartNumbering.ActionKey + "=tens", lang);
            var ex = Assert.Throws<InvalidOperationException>(() => SlideNumbering.Split(doc, planned, units, lang));
            Assert.Equal(SlideNumbering.CopyNotice.Get(lang), ex.Message);
            Assert.All(units, u => Assert.Null(u.Objects.Single().Ref));
        }

        [Fact]
        public void CompatibilityFindingsBelongToBothPhysicalCopiesAndKeepTheirPublicObjectId()
        {
            var part = Part(60, 60);
            var first = Unit(part);
            var copy = Unit(part with { Transform = new Transform(160, 70) });
            var page = SlideNumbering.Inspect(new[] { first, copy });
            var hits = PatentCheck.Findings(Reg, page, PatentProfiles.CommonSafe, new PreflightOptions())
                .Where(row => row.Finding.RuleId == PreflightRules.PartUnnumbered.Id).ToList();
            Assert.Equal(2, hits.Count);
            Assert.Contains(hits, f => ReferenceEquals(f.Unit, first));
            Assert.Contains(hits, f => ReferenceEquals(f.Unit, copy));
            Assert.All(hits, f => Assert.Equal(part.Id, f.Finding.ObjectId));
        }

        [Fact]
        public void ALeaderOutsideBothCopiesReportsAnAmbiguousTargetOnItsOwnShape()
        {
            var part = Part(60, 60);
            var original = Unit(part);
            var copy = Unit(part with { Transform = new Transform(160, 70) });
            var withLeader = ReferenceNumerals.Insert(Reg, original.Doc, original.Doc.Pages[0].Id, new Vec2(60, 60),
                new Vec2(80, 40), "Gear", part.Id, "10").Doc;
            var leader = Unit(withLeader.Objects.Values.Single(o => o.Type == PatentIds.Numeral));
            var page = SlideNumbering.Inspect(new[] { copy, leader, original });
            Assert.Null(page.Doc.Get(part.Id));
            var hits = PatentCheck.Findings(Reg, page, PatentProfiles.CommonSafe, new PreflightOptions());
            var hit = Assert.Single(hits, x => x.Finding.RuleId == PreflightRules.LeadTarget.Id);
            Assert.Same(leader, hit.Unit);
            Assert.Contains("shared", hit.Finding.Message.En);
            Assert.Contains("mehrere PowerPoint-Formen", hit.Finding.Message.De);
        }

        [Fact]
        public void CopiedAssemblyKeepsItsOwnLeaderAndReferenceInTheReadOnlyPage()
        {
            var part = Part(60, 60);
            var single = Unit(part);
            var withNumber = ReferenceNumerals.Insert(Reg, single.Doc, single.Doc.Pages[0].Id, new Vec2(60, 60), new Vec2(70, 40), "Gear", part.Id, "20").Doc;
            var n = withNumber.Objects.Values.Single(o => o.Type == PatentIds.Numeral);
            var first = new SketchUnit(null!, "same-unit", withNumber, default);
            var copyDoc = ReferenceNumerals.SetSuffix(withNumber, n.Id, "a");
            var copy = new SketchUnit(null!, "same-unit", copyDoc, default);
            var units = new[] { first, copy };
            var page = SlideNumbering.Inspect(units);
            foreach (var numeral in page.Doc.Objects.Values.Where(o => o.Type == PatentIds.Numeral))
            {
                var attached = numeral.Attach![0]!.ObjectId;
                Assert.Same(page.Owners[numeral.Id].Unit, page.Owners[attached].Unit);
            }
            Assert.Equal(4, page.Doc.Objects.Count);
            Assert.Equal("Gear", page.Doc.References["20"].Label);
            Assert.Same(part, single.Doc.Get(part.Id));
            Assert.Equal(new[] { "20", "20a" }, page.Doc.Objects.Values.Where(o => o.Type == PatentIds.Numeral)
                .Select(ReferenceNumerals.NumeralOf).OrderBy(x => x));
        }

        [Fact]
        public void NumeralsContinueAfterTheOtherSlidesAndBecomeUnitsOfTheirOwn()
        {
            var a = Unit(Part(60, 60));
            var b = Unit(Part(180, 60));
            var units = new[] { a, b };
            var slide = SketchUnits.Combined(units);
            // Slide 1 already uses numeral 10 (on a numeral object) and has 20 in its reference list.
            var other = SketchUnits.Combined(new[] { Unit(Part(60, 60)) });
            other = ReferenceNumerals.Insert(Reg, other, other.Pages[0].Id, new Vec2(60, 60), new Vec2(80, 40), "Gear", null, "10").Doc;
            other = Edits.SetReference(other, "20", "Shaft");
            var elsewhere = new[] { OtherPage.Of("1", other) };
            Assert.Equal(new[] { "10", "20" }, elsewhere[0].Numerals.Select(n => n.Numeral).OrderBy(n => n));
            var doc = slide;

            var commands = PageActions.For(Reg, doc, doc.Pages[0].Id);
            Assert.Equal(2, commands.Count);
            var ran = PageActions.Run(Reg, doc, doc.Pages[0].Id, PartNumbering.ActionKey + "=tens", Lang.En, elsewhere);
            // The other slide's entries are not copied into this slide; only the new numeral's entry is.
            Assert.Equal(new[] { "30" }, ran.References.Keys);
            var (changed, added) = SlideNumbering.Split(doc, ran, units);
            // Both parts got a numeral (their units are redrawn), each new numeral is its own unit, after 10 and 20.
            Assert.Equal(2, changed.Count);
            Assert.Equal(2, added.Count);
            Assert.All(added, n => Assert.Equal(PatentIds.Numeral, n.Type));
            // The two identical parts share one numeral (same feature, same sign), the first free one after 10 and 20.
            Assert.All(added, n => Assert.Equal("30", ReferenceNumerals.NumeralOf(n)));
        }

        [Fact]
        public void APartNumberedOnAnotherSlideKeepsItsNumeral()
        {
            var units = new[] { Unit(Part(60, 60)) };
            var slide = SketchUnits.Combined(units);
            // Slide 1 shows the same part with numeral 40 "Gear".
            var other = SketchUnits.Combined(new[] { Unit(Part(60, 60)) });
            var part = other.ObjectsOn(other.Pages[0]).Single();
            other = ReferenceNumerals.Insert(Reg, other, other.Pages[0].Id, new Vec2(part.Transform.X, part.Transform.Y), new Vec2(80, 40), "Gear", part.Id, "40").Doc;
            var ran = PageActions.Run(Reg, slide, slide.Pages[0].Id, PartNumbering.ActionKey + "=tens", Lang.En, new[] { OtherPage.Of("1", other) });
            var (_, added) = SlideNumbering.Split(slide, ran, units);
            Assert.Equal("40", ReferenceNumerals.NumeralOf(Assert.Single(added)));
            Assert.Equal("Gear", ran.References["40"].Label);
        }

        [Fact]
        public void TheRibbonOffersNumberAllPartsAsADynamicMenu()
        {
            var old = RibbonCache.Folder;
            var dir = Path.Combine(Path.GetTempPath(), "isk-ribbon-" + Guid.NewGuid().ToString("N"));
            try
            {
                RibbonCache.Folder = dir;
                Connect.WarmRibbonCache();
                var xml = System.Xml.Linq.XDocument.Parse(RibbonCache.Load(Lang.De)!);
                var menu = xml.Descendants().Single(e => (string?)e.Attribute("id") == "IskMenuNumberParts");
                Assert.Equal("dynamicMenu", menu.Name.LocalName);
                Assert.Equal("Alle Teile nummerieren", (string?)menu.Attribute("label"));
                // The callbacks the menu names exist on the add-in.
                Assert.NotNull(typeof(Connect).GetMethod((string)menu.Attribute("getContent")!));
                Assert.NotNull(typeof(Connect).GetMethod("OnNumberParts"));
                Assert.NotNull(typeof(Connect).GetMethod((string)menu.Attribute("getImage")!));
            }
            finally
            {
                RibbonCache.Folder = old;
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
    }

    // Integration entry point for the real PowerPoint scenario review-numbering.ps1.
    public static class NativeNumberingChecks
    {
        public static void CheckNativeCopies(object nativeSlide, object nativePresentation)
        {
            var slide = (PowerPoint.Slide)nativeSlide;
            var pres = (PowerPoint.Presentation)nativePresentation;
            var doc = Unit(Part(60, 60)).Doc;
            var original = SketchUnits.Draw(slide, Reg, doc, Lang.En)!;
            var second = SketchUnits.Draw(slide, Reg, Edits.Move(doc, doc.Objects.Keys.ToArray(), new Vec2(65, 0)), Lang.En)!;
            var count = slide.Shapes.Count;
            Assert.NotEqual(original.Id, second.Id);
            Assert.Equal(original.Tags["ISK_ID"], second.Tags["ISK_ID"]);
            var hits = PatentCheck.Run(pres, Reg, PatentProfiles.CommonSafe)
                .Where(x => x.SlideId == slide.SlideID && x.Finding.RuleId == PreflightRules.PartUnnumbered.Id).ToList();
            Assert.Equal(new[] { original.Id, second.Id }.OrderBy(x => x), hits.Select(x => x.ShapeId!.Value).OrderBy(x => x));
            var originalTag = SketchUnits.ModelTag(original);
            var secondTag = SketchUnits.ModelTag(second);
            var ex = Assert.Throws<InvalidOperationException>(() => SlideNumbering.Run(slide.Application, Reg, Lang.En, slide, PartNumbering.ActionKey + "=tens"));
            Assert.Equal(SlideNumbering.CopyNotice.En, ex.Message);
            Assert.Equal(count, slide.Shapes.Count);
            Assert.Equal(originalTag, SketchUnits.ModelTag(original));
            Assert.Equal(secondTag, SketchUnits.ModelTag(second));
        }
    }
}
