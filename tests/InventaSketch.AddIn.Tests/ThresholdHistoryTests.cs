using System;
using System.Windows.Forms;
using InventaSketch.AddIn.OnSlide;
using Xunit;

namespace InventaSketch.AddIn.Tests
{
    public class ThresholdHistoryTests
    {
        private sealed class MessageWindow : NativeWindow, IDisposable
        {
            public MessageWindow() => CreateHandle(new CreateParams { Parent = new IntPtr(-3) }); // HWND_MESSAGE
            public void Dispose() => DestroyHandle();
        }

        [Fact]
        public void WindowCookieRestoresAnOpenSessionAndExpiresWhenItsWindowClosesWhileDisconnected()
        {
            var first = new ThresholdHistory("{}");
            var second = new ThresholdHistory("other");
            IntPtr firstHandle;
            using (var other = new MessageWindow())
            {
                second.RememberWindow(other.Handle);
                using (var window = new MessageWindow())
                {
                    firstHandle = window.Handle;
                    first.RememberWindow(firstHandle);
                    Assert.Same(first, ThresholdHistory.WindowHistory(firstHandle));
                    Assert.Same(second, ThresholdHistory.WindowHistory(other.Handle));
                }
                Assert.Null(ThresholdHistory.WindowHistory(firstHandle));
                Assert.Same(second, ThresholdHistory.WindowHistory(other.Handle));
            }
        }
    }
}
