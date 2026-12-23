using System.Windows;
using System.Windows.Threading;
using Fliquora.Desktop.Interop;

namespace Fliquora.Desktop.UI;

/// <summary>Light dismissal for a non-activating wheel, independent of drag shortcuts.</summary>
internal sealed class OutsideClickDismissal : IDisposable
{
    private readonly Window _window;
    private readonly IGlobalPointerListener _pointer;
    private readonly Func<Point, bool> _contains;
    private readonly Func<bool> _canDismiss;
    private readonly Action _dismiss;
    private int _generation;
    private bool _initialDragRelease, _disposed;

    public OutsideClickDismissal(Window window, Func<Point, bool> contains, Func<bool> canDismiss, Action dismiss)
        : this(window, new GlobalPointerListener(), contains, canDismiss, dismiss) { }

    internal OutsideClickDismissal(Window window, IGlobalPointerListener pointer, Func<Point, bool> contains,
        Func<bool> canDismiss, Action dismiss)
    {
        _window = window; _pointer = pointer; _contains = contains; _canDismiss = canDismiss; _dismiss = dismiss;
        _pointer.PointerObserved += OnPointer;
        _window.IsVisibleChanged += OnVisibilityChanged;
        _window.Closed += OnClosed;
        UpdateListening();
    }

    private void OnVisibilityChanged(object sender, DependencyPropertyChangedEventArgs args) => UpdateListening();
    private void OnClosed(object? sender, EventArgs args) => Dispose();

    private void UpdateListening()
    {
        _generation++;
        if (_window.IsVisible)
        {
            try { _initialDragRelease = _pointer.Start(); }
            catch (Exception error) { App.LogCrash("Click-away dismissal", error); }
        }
        else { _pointer.Stop(); _initialDragRelease = false; }
    }

    private void OnPointer(GlobalPointerEvent input)
    {
        // Never hide windows from inside the native hook. Also reject input from a prior showing.
        int generation = _generation;
        _window.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            if (_disposed || generation != _generation || !_window.IsVisible) return;
            bool shouldCheck = !input.IsLeftRelease || _initialDragRelease;
            if (input.IsLeftPress || input.IsLeftRelease) _initialDragRelease = false;
            if (shouldCheck && _canDismiss() && !_contains(input.Position)) _dismiss();
        }));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true; _generation++;
        _window.IsVisibleChanged -= OnVisibilityChanged;
        _window.Closed -= OnClosed;
        _pointer.PointerObserved -= OnPointer;
        _pointer.Dispose();
    }
}
