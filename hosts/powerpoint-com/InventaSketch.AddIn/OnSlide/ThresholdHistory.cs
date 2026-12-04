using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Office = Microsoft.Office.Core;
using PowerPoint = Microsoft.Office.Interop.PowerPoint;

namespace InventaSketch.AddIn.OnSlide
{
    /// <summary>PowerPoint records replacing a shape in Undo, but does not record changes to custom document
    /// properties. A hidden shape on the slide master carries the native undo state; the document property is
    /// the exchange format. An open presentation only consults markers created in its own editing session.</summary>
    internal sealed class ThresholdHistory
    {
        private const string Owner = "ISK_LIMIT_HISTORY";
        private static readonly Dictionary<PowerPoint.Presentation, ThresholdHistory> Open = new();

        private readonly string _token = Guid.NewGuid().ToString("N");
        private readonly string _initial;
        private string _mirrored;

        private ThresholdHistory(string initial) { _initial = initial; _mirrored = initial; }

        private static PowerPoint.Shape? Marker(PowerPoint.Presentation p)
        {
            foreach (PowerPoint.Shape shape in p.SlideMaster.Shapes)
                if (shape.Name.StartsWith("__ISK_LIMIT_HISTORY", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(shape.Tags[Owner]))
                    return shape;
            return null;
        }

        private string NativeValue(PowerPoint.Presentation p)
        {
            var marker = Marker(p);
            return marker != null && string.Equals(marker.Tags[Owner], _token, StringComparison.OrdinalIgnoreCase)
                ? marker.AlternativeText : _initial;
        }

        internal static string Read(PowerPoint.Presentation p, string stored) =>
            Open.TryGetValue(p, out var history) && history._mirrored == stored ? history.NativeValue(p) : stored;

        internal static void Set(PowerPoint.Presentation p, string stored, string value)
        {
            if (!Open.TryGetValue(p, out var history) || history._mirrored != stored)
                Open[p] = history = new ThresholdHistory(stored);
            var previous = Marker(p);
            var next = p.SlideMaster.Shapes.AddShape(Office.MsoAutoShapeType.msoShapeRectangle, 0, 0, 1, 1);
            var writing = false;
            try
            {
                next.Visible = Office.MsoTriState.msoFalse;
                next.Name = "__ISK_LIMIT_HISTORY_" + history._token;
                next.Tags.Add(Owner, history._token);
                next.AlternativeText = value;
                writing = true;
                DocumentMirror.WriteSetting(p, ValueDocSettings.LimitsTag, value);
                previous?.Delete();
                history._mirrored = value;
            }
            catch
            {
                try { next.Delete(); } catch (COMException) { }
                if (writing)
                {
                    try { Store(p, stored); }
                    catch (COMException ex) { Log.Error("Restore previous check limits", ex); }
                }
                throw;
            }
        }

        internal static void BeforeSave(PowerPoint.Presentation p)
        {
            if (!Open.TryGetValue(p, out var history)) return;
            var stored = ValueDocSettings.StoredThresholdText(p);
            if (history._mirrored != stored) return;
            var value = history.NativeValue(p);
            if (value == stored) return;
            Store(p, value);
            history._mirrored = value;
        }

        private static void Store(PowerPoint.Presentation p, string value)
        {
            if (value.Length == 0) DocumentMirror.RemoveSetting(p, ValueDocSettings.LimitsTag);
            else DocumentMirror.WriteSetting(p, ValueDocSettings.LimitsTag, value);
        }

        internal static void Close(PowerPoint.Presentation p) => Open.Remove(p);
    }
}
