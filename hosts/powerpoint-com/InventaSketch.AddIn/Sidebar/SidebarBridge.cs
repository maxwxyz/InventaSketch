using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using InventaSketch.AddIn.OnSlide;
using InventaSketch.Core;
using Office = Microsoft.Office.Core;
using PowerPoint = Microsoft.Office.Interop.PowerPoint;

namespace InventaSketch.AddIn.Sidebar
{
    /// <summary>
    /// Message protocol between the sidebar editor (TypeScript, combridge.ts) and the COM add-in:
    /// The editor announces readiness. Selection and presence messages supply a per-window/slide context.
    /// Native edits (place, units, checkThresholds) echo that context and receive an acknowledgement for their request ID.
    /// Payloads are compact InventaSketch documents; the add-in draws them natively with the full C# engine.
    /// </summary>
    internal sealed class SidebarBridge : IDisposable
    {
        private readonly PowerPoint.Application _app;
        private readonly Func<Registry> _registry;
        private readonly Func<Lang> _lang;
        private readonly Func<string, bool> _place;
        internal readonly PowerPoint.DocumentWindow Window;
        internal readonly PowerPoint.Presentation Presentation;
        internal readonly Office.CustomTaskPane Pane;
        internal readonly TaskPaneControl Content;
        private int? _slideId;
        private string _context = "";
        private bool _applying;
        private readonly string _paneId = Guid.NewGuid().ToString("N");
        private int? _lastRequest;
        private bool _lastAccepted;
        private string? _lastError;

        // Reading the automation snapshot must never issue a context or change a slide.
        internal string State() => JsonSerializer.Serialize(new
        {
            pane = _paneId, ready = Content.EditorReady, context = _context, slideId = _slideId, presentation = Presentation.Name,
            request = _lastRequest, accepted = _lastAccepted, error = _lastError, script = Content.LastScript
        });

        private void Acknowledge(int id, bool ok, string? error = null)
        {
            _lastRequest = id; _lastAccepted = ok; _lastError = error;
            Content.Post(JsonSerializer.Serialize(new { type = "ack", id, ok, error }));
        }

        public SidebarBridge(PowerPoint.Application app, PowerPoint.DocumentWindow window, Office.CustomTaskPane pane,
            TaskPaneControl content, Func<Registry> registry, Func<Lang> lang, Func<string, bool> place)
        {
            _app = app; _registry = registry; _lang = lang; _place = place;
            Window = window; Presentation = window.Presentation; Pane = pane; Content = content;
            content.MessageReceived += OnMessage;
        }

        public void Dispose()
        {
            Content.MessageReceived -= OnMessage;
            InvalidateContext();
            try { Pane.Delete(); } catch (System.Runtime.InteropServices.COMException) { /* Office closed its window. */ }
            finally { if (!Content.IsDisposed) Content.Dispose(); }
        }

        internal void InvalidateContext() { _slideId = null; _context = ""; }

        private string Context(PowerPoint.Slide slide)
        {
            if (_slideId != slide.SlideID) { _slideId = slide.SlideID; _context = Guid.NewGuid().ToString("N"); }
            return _context;
        }

        internal static bool MatchesContext(string current, JsonElement message) => current.Length != 0 &&
            message.TryGetProperty("context", out var context) && context.ValueKind == JsonValueKind.String &&
            string.Equals(current, context.GetString(), StringComparison.Ordinal);

        private PowerPoint.Slide? ActiveSlide() => _app.Windows.Count > 0 && Window.HWND == _app.ActiveWindow.HWND
            ? Window.View.Slide as PowerPoint.Slide : null;

        private PowerPoint.Slide Target(JsonElement message)
        {
            if (Pane.Visible && ActiveSlide() is { } slide && MatchesContext(Context(slide), message)) return slide;
            throw new InvalidOperationException(_lang() == Lang.De
                ? "Die Folie hat gewechselt. Bitte das Element auf der aktuellen Folie erneut auswählen."
                : "The slide changed. Select the element again on the current slide.");
        }

        /// <summary>Called by the on-slide controller when an InventaSketch unit is selected.</summary>
        public void UnitSelected(SketchUnit unit)
        {
            if (_applying || !Pane.Visible || ActiveSlide() is not { } slide || unit.Shape.Parent is not PowerPoint.Slide source ||
                !slide.Equals(source)) return;
            var json = JsonSerializer.Serialize(new { type = "selection", context = Context(slide), unitId = unit.Id, payload = DocumentJson.ToCompact(unit.Doc),
                checkThresholds = CurrentThresholds() });
            Content.Post(json);
        }

        /// <summary>Modules hidden in the ribbon ("Show and hide modules") are hidden in the sidebar library too.</summary>
        public void PushHiddenModules()
        {
            Content.Post(JsonSerializer.Serialize(new { type = "hiddenModules", ids = AddInSettings.HiddenModules.ToArray() }));
        }

        /// <summary>Tells the editor which units are on the current slide (cheap: reads only the ISK_ID tags).</summary>
        public void SlideUnits(PowerPoint.Slide slide)
        {
            if (_applying) return;
            var ids = new List<string>();
            foreach (PowerPoint.Shape s in slide.Shapes)
            {
                var id = DocumentMirror.ParseName(s.Name)?.Id ?? s.Tags["ISK_ID"];
                if (!string.IsNullOrEmpty(id)) ids.Add(id);
            }
            Content.Post(JsonSerializer.Serialize(new { type = "present", context = Context(slide), unitIds = ids, checkThresholds = CurrentThresholds() }));
        }

        private JsonElement? CurrentThresholds()
        {
            var text = ValueDocSettings.ExplicitThresholdText(Window.Presentation);
            if (text.Length == 0) return null;
            try { return JsonSerializer.Deserialize<JsonElement>(text); }
            catch (JsonException ex) { Log.Error("Sidebar check limits", ex); return null; }
        }

        private void OnMessage(string json)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var type = root.TryGetProperty("type", out var t) ? t.GetString() : null;
            switch (type)
            {
                case "ready":
                    Log.Info("Sidebar ready");
                    PushHiddenModules();
                    PushCurrentSelection();
                    break;
                case "place":
                case "checkThresholds":
                case "units":
                    {
                        var id = root.GetProperty("id").GetInt32();
                        try
                        {
                            var slide = Target(root);
                            if (type == "place")
                            {
                                if (!_place(root.GetProperty("itemId").GetString() ?? ""))
                                    throw new InvalidOperationException(_lang() == Lang.De ? "Einfügen fehlgeschlagen." : "Could not insert the element.");
                            }
                            else if (type == "units") ApplyUnits(slide, root);
                            else
                            {
                                var p = Window.Presentation;
                                var element = root.GetProperty("checkThresholds");
                                var limits = JsonSerializer.Deserialize<Dictionary<string, CheckRange>>(element.GetRawText(), DocumentJson.Options)
                                    ?? throw new ArgumentException("Missing check limits.");
                                var specs = CheckLimitSpec.For(_registry().Types).ToDictionary(s => s.Key);
                                var settings = new DocumentSettings();
                                foreach (var pair in limits)
                                    settings = settings.WithCheckLimit(specs[pair.Key], pair.Value.Min, pair.Value.Max);
                                if (ValueDocSettings.ExplicitThresholdText(p) != ValueDocSettings.ThresholdText(settings))
                                {
                                    _app.StartNewUndoEntry();
                                    ValueDocSettings.SetThresholds(p, settings);
                                }
                            }
                            Acknowledge(id, true);
                        }
                        catch (Exception ex)
                        {
                            Log.Error("Sidebar units", ex);
                            Acknowledge(id, false, ex.Message);
                        }
                        break;
                    }
            }
        }

        internal void PushCurrentSelection()
        {
            try
            {
                if (ActiveSlide() is not { } slide) return;
                SlideUnits(slide);
                var sel = Window.Selection;
                if (sel.Type != PowerPoint.PpSelectionType.ppSelectionShapes || sel.ShapeRange.Count != 1) return;
                var unit = SketchUnits.Read(sel.ShapeRange[1]);
                if (unit is not null) UnitSelected(unit);
            }
            catch (Exception ex)
            {
                Log.Error("Sidebar selection", ex);
            }
        }

        /// <summary>Draws new units, replaces existing ones (same ISK_ID) and removes deleted ones — one undo step.</summary>
        private void ApplyUnits(PowerPoint.Slide slide, JsonElement root)
        {
            var registry = _registry();
            // Validate every removal and payload before opening an undo step or deleting existing shapes.
            var removeIds = root.TryGetProperty("remove", out var remove)
                ? remove.EnumerateArray().Select(e => e.GetString() ?? "").Distinct(StringComparer.Ordinal).ToArray() : Array.Empty<string>();
            var models = root.GetProperty("units").EnumerateArray().Select(u =>
            {
                var id = u.GetProperty("id").GetString() ?? "";
                var model = SketchUnits.OwnedModel(u.GetProperty("payload").GetString(), id, null) ??
                    throw new ArgumentException(_lang() == Lang.De ? "Das Modell passt nicht zur ausgewählten Einheit."
                        : "The model does not match the selected unit.");
                return (Id: id, Doc: model);
            }).ToArray();
            var sent = new HashSet<string>(models.Select(m => m.Id), StringComparer.Ordinal);
            if (sent.Count != models.Length) throw new ArgumentException(_lang() == Lang.De
                ? "Mehrere Änderungen betreffen dieselbe Modell-ID." : "Multiple edits target the same model ID.");
            var requested = new HashSet<string>(sent, StringComparer.Ordinal);
            requested.UnionWith(removeIds);
            var existing = new Dictionary<string, SketchUnit>(StringComparer.Ordinal);
            foreach (PowerPoint.Shape shape in slide.Shapes)
            {
                var key = DocumentMirror.ParseName(shape.Name)?.Id ?? shape.Tags["ISK_ID"];
                if (string.IsNullOrEmpty(key) || !requested.Contains(key)) continue;
                if (existing.ContainsKey(key))
                    throw new InvalidOperationException(_lang() == Lang.De ? "Kopien teilen eine Modell-ID. Bitte die gewünschte Kopie direkt auf der Folie bearbeiten."
                        : "Copies share a model ID. Edit the intended copy directly on the slide.");
                existing.Add(key, SketchUnits.Read(shape) ?? throw new InvalidOperationException(_lang() == Lang.De
                    ? "Das vorhandene Folienelement konnte nicht gelesen werden." : "The existing slide element could not be read."));
            }
            _applying = true;
            try
            {
                _app.StartNewUndoEntry();
                // Models before/after this change, so units depending on them (wall joints, openings) are redrawn as well.
                var before = new List<SketchDocument?>();
                var after = new List<SketchDocument?>();
                PowerPoint.Shape? last = null;
                foreach (var (unitId, model) in models)
                {
                    after.Add(model);
                    if (existing.TryGetValue(unitId, out var unit))
                    {
                        before.Add(unit.Doc);
                        last = SketchUnits.Replace(slide, unit, model, registry, _lang());
                    }
                    else
                        last = SketchUnits.Draw(slide, registry, model, _lang());
                    if (last is null) throw new InvalidOperationException(_lang() == Lang.De ? "Die Einheit konnte nicht gezeichnet werden."
                        : "The unit could not be drawn.");
                }
                foreach (var rid in removeIds)
                    if (!sent.Contains(rid) && existing.TryGetValue(rid, out var gone))
                    {
                        before.Add(gone.Doc);
                        gone.Shape.Delete();
                    }
                SketchUnits.RedrawDependents(slide, registry, _lang(), before, after, sent);
                last?.Select(Office.MsoTriState.msoTrue);
            }
            finally
            {
                _applying = false;
            }
        }
    }
}
