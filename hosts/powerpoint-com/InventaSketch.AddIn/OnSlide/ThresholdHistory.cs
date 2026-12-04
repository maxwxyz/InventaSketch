using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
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
        private static readonly ConditionalWeakTable<PowerPoint.Presentation, ThresholdHistory> Open = new();
        private static readonly Dictionary<IntPtr, ThresholdHistory> Windows = new();

        private readonly string _token = Guid.NewGuid().ToString("N");
        private readonly string _initial;
        private string _mirrored;
        private IntPtr _presentationIdentity;

        internal ThresholdHistory(string initial) { _initial = initial; _mirrored = initial; }

        // While the add-in is disconnected it cannot receive PresentationClose. Keep no strong reference to the
        // presentation or its RCW. A volatile cookie on each actual document window recovers this Undo session
        // even if the RCW was collected. A closed window loses its cookie, including when its HWND is reused.
        private string WindowCookie => "InventaSketch.ThresholdHistory." + _token;
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool SetProp(IntPtr window, string key, IntPtr value);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetProp(IntPtr window, string key);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr RemoveProp(IntPtr window, string key);

        private static IntPtr Identity(PowerPoint.Presentation p)
        {
            var pointer = Marshal.GetIUnknownForObject(p);
            Marshal.Release(pointer); // A numeric comparison only; the cache never owns an IUnknown reference.
            return pointer;
        }

        private static bool Find(PowerPoint.Presentation p, out ThresholdHistory history)
        {
            if (Open.TryGetValue(p, out history)) return true;
            if (Windows.Count > 0)
            {
                foreach (var handle in Windows.Keys.ToArray()) WindowHistory(handle);
                foreach (PowerPoint.DocumentWindow window in p.Windows)
                    if (Windows.TryGetValue(new IntPtr(window.HWND), out history) && history._presentationIdentity == Identity(p))
                    {
                        Open.Add(p, history);
                        return true;
                    }
            }
            return false;
        }

        internal static ThresholdHistory? WindowHistory(IntPtr hwnd)
        {
            if (!Windows.TryGetValue(hwnd, out var history)) return null;
            if (GetProp(hwnd, history.WindowCookie) != IntPtr.Zero) return history;
            Windows.Remove(hwnd);
            return null;
        }

        internal void RememberWindow(IntPtr hwnd)
        {
            if (Windows.TryGetValue(hwnd, out var old)) RemoveProp(hwnd, old.WindowCookie);
            if (SetProp(hwnd, WindowCookie, new IntPtr(1))) Windows[hwnd] = this;
            else Windows.Remove(hwnd);
        }

        private static void Remember(PowerPoint.Presentation p, ThresholdHistory history)
        {
            Open.Remove(p);
            Open.Add(p, history);
            history._presentationIdentity = Identity(p);
            foreach (PowerPoint.DocumentWindow window in p.Windows)
                history.RememberWindow(new IntPtr(window.HWND));
        }

        private PowerPoint.Shape? Marker(PowerPoint.Presentation p)
        {
            PowerPoint.Shape? old = null;
            foreach (PowerPoint.Shape shape in p.SlideMaster.Shapes)
                if (shape.Name.StartsWith("__ISK_LIMIT_HISTORY", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(shape.Tags[Owner]))
                {
                    if (string.Equals(shape.Tags[Owner], _token, StringComparison.OrdinalIgnoreCase)) return shape;
                    old ??= shape;
                }
            return old;
        }

        private string NativeValue(PowerPoint.Presentation p)
        {
            var marker = Marker(p);
            return marker != null && string.Equals(marker.Tags[Owner], _token, StringComparison.OrdinalIgnoreCase)
                ? marker.AlternativeText : _initial;
        }

        internal static string Read(PowerPoint.Presentation p, string stored) =>
            Find(p, out var history) && history._mirrored == stored ? history.NativeValue(p) : stored;

        internal static void Set(PowerPoint.Presentation p, string stored, string value)
        {
            if (!Find(p, out var history) || history._mirrored != stored)
            {
                history = new ThresholdHistory(stored);
                Remember(p, history);
            }
            var previous = history.Marker(p);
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
            if (!Find(p, out var history)) return;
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

        internal static void Close(PowerPoint.Presentation p)
        {
            if (!Find(p, out var history)) return;
            Open.Remove(p);
            foreach (var pair in Windows.Where(pair => pair.Value == history).ToArray())
            {
                RemoveProp(pair.Key, history.WindowCookie);
                Windows.Remove(pair.Key);
            }
        }
    }
}
