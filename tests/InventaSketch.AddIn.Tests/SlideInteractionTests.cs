using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using InventaSketch.AddIn.OnSlide;
using InventaSketch.Core;
using Xunit;
using static InventaSketch.AddIn.OnSlide.NativeMethods;

namespace InventaSketch.AddIn.Tests
{
    public class SlideInteractionTests
    {
        [Fact]
        public void TwoCurvesWithTheSameSwatchBoundsKeepTheirOwnColourPreviews()
        {
            Primitive[] Swatch(string colour) => new[] { Prim.Rect(0, 0, 6, 6, new Style { Fill = Fill.Solid(colour) }) };
            var red = Swatch("#FF0000");
            var blue = Swatch("#0000FF");
            Assert.Equal(Prim.Bounds(red), Prim.Bounds(blue));
            Assert.NotEqual(OnSlideController.PreviewKey(red, 26), OnSlideController.PreviewKey(blue, 26));
            Assert.Equal(OnSlideController.PreviewKey(red, 26), OnSlideController.PreviewKey(Swatch("#FF0000"), 26));
        }

        [Theory]
        [InlineData(WM_LBUTTONUP, false, -20, WM_LBUTTONUP, -20, true)] // last move was coalesced
        [InlineData(WM_LBUTTONUP, false, -45, WM_LBUTTONUP, -45, false)] // already previewed here
        [InlineData(WM_MOUSEMOVE, false, 200, WM_LBUTTONUP, -45, false)] // release went to another window
        [InlineData(WM_MOUSEMOVE, true, -20, WM_MOUSEMOVE, -20, false)]
        public void DragUsesTheActualReleaseOrTheLastHeldPosition(int message, bool held, int x, int next, int end, bool sample)
        {
            var actual = OnSlideController.DragInput(message, new POINT { X = x, Y = 40 }, new POINT { X = -45, Y = 40 }, held);
            Assert.Equal((next, end, sample), (actual.Message, actual.At.X, actual.FinalMove));
        }

        [Theory]
        [InlineData(200, 256, 42, 1.0, false)] // another document with the same slide ID
        [InlineData(100, 257, 42, 1.0, false)] // the next slide at identical zoom
        [InlineData(100, 256, 43, 1.0, false)] // a new pane covering the old rectangle
        [InlineData(100, 256, 42, 1.5, false)] // a different control scale
        [InlineData(100, 256, 42, 1.0, true)]
        public void IdenticalCoordinatesDoNotIdentifyTheSlide(int window, int slide, int pane, double scale, bool same)
        {
            SlideView View(int w, int s, int p, double d) => new(new SlideLocation(w, s),
                2, 10, 20, new IntPtr(p), new Rectangle(10, 20, 800, 480), new IntPtr(w), 400, 240, d);
            Assert.Equal(same, View(100, 256, 42, 1).SameAs(View(window, slide, pane, scale)));
        }

        [Fact]
        public void FailedSecondHookRollsBackAndCanBeRetriedWithoutDuplicates()
        {
            var removed = new List<IntPtr>();
            var fail = true;
            using var hooks = new InputHooks((type, _, _, _) =>
                type == WH_KEYBOARD && fail ? IntPtr.Zero : new IntPtr(type), handle => { removed.Add(handle); return true; });
            hooks.Install();
            Assert.False(hooks.Installed);
            Assert.Equal(new[] { new IntPtr(WH_MOUSE) }, removed);
            fail = false;
            hooks.Install();
            hooks.Install();
            Assert.True(hooks.Installed);
            hooks.Dispose();
            Assert.Equal(new[] { new IntPtr(WH_MOUSE), new IntPtr(WH_MOUSE), new IntPtr(WH_KEYBOARD) }, removed);
        }

        [Fact]
        public void DisposingWhileAnAddInButtonIsDownUnhooksImmediately()
        {
            HookProc? mouse = null;
            var removed = new List<IntPtr>();
            using var hooks = new InputHooks((type, callback, _, _) =>
            {
                if (type == WH_MOUSE) mouse = callback;
                return new IntPtr(type);
            }, handle => { removed.Add(handle); return true; });
            hooks.Mouse = (_, _, _) => true;
            hooks.Install();
            var data = Marshal.AllocHGlobal(Marshal.SizeOf<MOUSEHOOKSTRUCT>());
            try
            {
                Marshal.StructureToPtr(new MOUSEHOOKSTRUCT(), data, false);
                Assert.Equal(new IntPtr(1), mouse!(HC_ACTION, new IntPtr(WM_LBUTTONDOWN), data));
                hooks.Uninstall();
                Assert.Empty(removed); // normal disarming still pairs the press and release
                hooks.Dispose();
                Assert.Equal(new[] { new IntPtr(WH_MOUSE), new IntPtr(WH_KEYBOARD) }, removed);
                Assert.Null(hooks.Mouse);
            }
            finally { Marshal.FreeHGlobal(data); }
        }
    }
}
