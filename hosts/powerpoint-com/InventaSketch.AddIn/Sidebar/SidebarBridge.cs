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
    /// editor → add-in: {type:"ready"}, {type:"place", itemId} and {type:"units", id, units:[{id, payload}], remove:[unitId]};
    /// add-in → editor: {type:"ack", id, ok, error?}, {type:"selection", unitId, payload} and {type:"present", unitIds}
    /// (the units on the current slide, sent on every selection change so units deleted on the slide leave the editor).
    /// Payloads are compact InventaSketch documents; the add-in draws them natively with the full C# engine.
    /// </summary>
    internal sealed class SidebarBridge
    {
        private readonly PowerPoint.Application _app;
        private readonly Func<Registry> _registry;
        private readonly Func<Lang> _lang;
        private readonly Func<string, bool> _place;
        private TaskPaneControl? _pane;
        private bool _applying;

        public SidebarBridge(PowerPoint.Application app, Func<Registry> registry, Func<Lang> lang, Func<string, bool> place)
        {
            _app = app; _registry = registry; _lang = lang; _place = place;
        }

        public void Attach(TaskPaneControl pane)
        {
            if (ReferenceEquals(_pane, pane)) return;
            _pane = pane;
            pane.MessageReceived += OnMessage;
        }

        /// <summary>Called by the on-slide controller when an InventaSketch unit is selected.</summary>
        public void UnitSelected(SketchUnit unit)
        {
            if (_pane is null || _applying) return;
            var json = JsonSerializer.Serialize(new { type = "selection", unitId = unit.Id, payload = DocumentJson.ToCompact(unit.Doc),
                checkThresholds = CurrentThresholds() });
            _pane.Post(json);
        }

        /// <summary>Modules hidden in the ribbon ("Show and hide modules") are hidden in the sidebar library too.</summary>
        public void PushHiddenModules()
        {
            if (_pane is null) return;
            _pane.Post(JsonSerializer.Serialize(new { type = "hiddenModules", ids = AddInSettings.HiddenModules.ToArray() }));
        }

        /// <summary>Tells the editor which units are on the current slide (cheap: reads only the ISK_ID tags).</summary>
        public void SlideUnits(PowerPoint.Slide slide)
        {
            if (_pane is null || _applying) return;
            var ids = new List<string>();
            foreach (PowerPoint.Shape s in slide.Shapes)
            {
                var id = s.Tags["ISK_ID"];
                if (!string.IsNullOrEmpty(id)) ids.Add(id);
            }
            _pane.Post(JsonSerializer.Serialize(new { type = "present", unitIds = ids, checkThresholds = CurrentThresholds() }));
        }

        private JsonElement? CurrentThresholds()
        {
            var text = ValueDocSettings.ExplicitThresholdText(_app.ActivePresentation);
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
                    {
                        // Library click in the sidebar: insert at pointer on the slide (snapping, Esc cancels).
                        var itemId = root.TryGetProperty("itemId", out var it) ? it.GetString() : null;
                        Log.Info("Sidebar place " + itemId + ": " + (itemId is not null && _place(itemId)));
                        break;
                    }
                case "checkThresholds":
                case "units":
                    {
                        var id = root.GetProperty("id").GetInt32();
                        try
                        {
                            if (type == "units") ApplyUnits(root);
                            else
                            {
                                var p = _app.ActivePresentation;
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
                            _pane?.Post(JsonSerializer.Serialize(new { type = "ack", id, ok = true }));
                        }
                        catch (Exception ex)
                        {
                            Log.Error("Sidebar units", ex);
                            _pane?.Post(JsonSerializer.Serialize(new { type = "ack", id, ok = false, error = ex.Message }));
                        }
                        break;
                    }
            }
        }

        private void PushCurrentSelection()
        {
            try
            {
                if (_app.ActiveWindow.View.Slide is PowerPoint.Slide slide) SlideUnits(slide);
                var sel = _app.ActiveWindow.Selection;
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
        private void ApplyUnits(JsonElement root)
        {
            if (_app.Windows.Count == 0 || _app.ActiveWindow.View.Slide is not PowerPoint.Slide slide) throw new InvalidOperationException("No slide is shown.");
            var registry = _registry();
            var existing = new Dictionary<string, PowerPoint.Shape>(StringComparer.Ordinal);
            foreach (PowerPoint.Shape s in slide.Shapes)
                if (SketchUnits.IsUnit(s)) existing[s.Tags["ISK_ID"]] = s;
            _applying = true;
            try
            {
                _app.StartNewUndoEntry();
                // Models before/after this change, so units depending on them (wall joints, openings) are redrawn as well.
                var before = new List<SketchDocument?>();
                var after = new List<SketchDocument?>();
                var sent = new HashSet<string>(StringComparer.Ordinal);
                if (root.TryGetProperty("remove", out var remove))
                    foreach (var r in remove.EnumerateArray())
                        if (r.GetString() is string rid && existing.TryGetValue(rid, out var gone))
                        {
                            before.Add(SketchUnits.Read(gone)?.Doc);
                            gone.Delete();
                            existing.Remove(rid);
                        }
                PowerPoint.Shape? last = null;
                foreach (var u in root.GetProperty("units").EnumerateArray())
                {
                    var unitId = u.GetProperty("id").GetString() ?? "";
                    var model = DocumentJson.FromCompact(u.GetProperty("payload").GetString() ?? "");
                    sent.Add(unitId);
                    after.Add(model);
                    if (existing.TryGetValue(unitId, out var shape) && SketchUnits.Read(shape) is SketchUnit unit)
                    {
                        before.Add(unit.Doc);
                        last = SketchUnits.Replace(slide, unit, model, registry, _lang());
                    }
                    else
                        last = SketchUnits.Draw(slide, registry, model, _lang());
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
