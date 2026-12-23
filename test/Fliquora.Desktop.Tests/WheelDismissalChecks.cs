using System.Windows;
using System.Windows.Threading;
using Fliquora.Desktop.Interop;
using Fliquora.Desktop.UI;

namespace Fliquora.Desktop.Tests;

internal static class WheelDismissalChecks
{
    public static void Run()
    {
        var window = new Window { Width = 240, Height = 180, ShowActivated = false, ShowInTaskbar = false };
        var pointer = new PointerSource();
        bool modal = false;
        using var dismissal = new OutsideClickDismissal(window, pointer,
            point => new Rect(-300, -150, 200, 120).Contains(point), () => !modal, window.Hide);
        try
        {
            window.Show(); Pump();
            Assert.Equal(1, pointer.Starts);
            Assert.False(window.IsActive); // A click-away must not depend on Deactivated.
            pointer.Send(new(new Point(-250, -100), IsLeftPress: true)); Pump();
            Assert.True(window.IsVisible);

            modal = true;
            pointer.Send(new(new Point(800, 500))); Pump();
            Assert.True(window.IsVisible);
            modal = false;

            // A queued click from an older showing must not dismiss a freshly reopened wheel.
            pointer.Send(new(new Point(800, 500)));
            window.Hide(); window.Show(); Pump();
            Assert.True(window.IsVisible);
            pointer.Send(new(new Point(800, 500))); Pump();
            Assert.False(window.IsVisible);
            Assert.Equal(pointer.Starts, pointer.Stops);

            // Showing during an existing Explorer drag does not hide until an outside release.
            pointer.StartWithLeftDown = true;
            window.Show(); Pump(); Assert.True(window.IsVisible);
            pointer.Send(new(new Point(-250, -100), IsLeftRelease: true)); Pump();
            Assert.True(window.IsVisible);
            pointer.Send(new(new Point(800, 500), IsLeftRelease: true)); Pump();
            Assert.True(window.IsVisible); // Its initial drag already ended inside.
            window.Hide(); window.Show(); Pump();
            pointer.Send(new(new Point(800, 500), IsLeftRelease: true)); Pump();
            Assert.False(window.IsVisible);

            // Dragging the wheel itself must not be confused with an incoming file drop.
            window.Show(); Pump();
            pointer.Send(new(new Point(-250, -100), IsLeftPress: true)); Pump();
            pointer.Send(new(new Point(800, 500), IsLeftRelease: true)); Pump();
            Assert.True(window.IsVisible);
            dismissal.Dispose();
            pointer.Send(new(new Point(800, 500))); Pump();
            Assert.True(window.IsVisible);
            Assert.True(pointer.Disposed);
        }
        finally { window.Close(); }
    }

    private static void Pump()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }

    private sealed class PointerSource : IGlobalPointerListener
    {
        public event Action<GlobalPointerEvent>? PointerObserved;
        public bool StartWithLeftDown, Disposed;
        public int Starts, Stops;
        private bool _active;
        public bool Start() { _active = true; Starts++; return StartWithLeftDown; }
        public void Stop() { if (_active) { Stops++; _active = false; } }
        public void Send(GlobalPointerEvent input) => PointerObserved?.Invoke(input);
        public void Dispose() { Stop(); Disposed = true; }
    }
}
