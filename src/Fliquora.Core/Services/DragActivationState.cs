namespace Fliquora.Core.Services;

/// <summary>Recognizes activation during a pointer drag; never obtains or invents file data.</summary>
public sealed class DragActivationState
{
    private readonly HashSet<string> _heldKeys = new(StringComparer.OrdinalIgnoreCase);
    private int _startX, _startY;
    private bool _down, _cancelled;
    public bool IsDragging { get; private set; }
    public void PointerDown(int x, int y) { _startX = x; _startY = y; _down = true; _cancelled = false; IsDragging = false; }
    public void PointerMove(int x, int y)
    {
        long dx = (long)x - _startX, dy = (long)y - _startY;
        if (_down && !_cancelled && dx * dx + dy * dy > 64) IsDragging = true;
    }
    public void PointerUp() { _down = false; IsDragging = false; }
    public bool KeyDown(string modifier) => _heldKeys.Add(modifier) && IsDragging && !_cancelled;
    public void KeyUp(string modifier) => _heldKeys.Remove(modifier);
    public void Cancel() { _cancelled = true; IsDragging = false; }
}

