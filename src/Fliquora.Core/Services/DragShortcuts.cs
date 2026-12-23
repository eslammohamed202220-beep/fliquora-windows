using Fliquora.Core.Models;

namespace Fliquora.Core.Services;

/// <summary>Shared validation and exact matching for UI recording and the native hook.</summary>
public static class DragShortcuts
{
    public const string Disabled = "Disabled";
    public static readonly string[] Choices = { "F6", "F7", "F8", "Shift", "Ctrl", "Alt", "Ctrl+Shift", "Ctrl+Alt", "Alt+Shift", "Ctrl+Alt+Shift", "Ctrl+F6", "Ctrl+F7", "Ctrl+F8", Disabled };
    public static string? Normalize(string? text)
    {
        if (string.Equals(text, Disabled, StringComparison.OrdinalIgnoreCase)) return Disabled;
        if (string.IsNullOrWhiteSpace(text)) return null;
        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        var modifiers = new HashSet<string>(); string? key = null;
        foreach (string raw in parts)
        {
            string part = raw.ToUpperInvariant() switch { "CONTROL" or "CTRL" => "Ctrl", "ALT" => "Alt", "SHIFT" => "Shift", _ => raw.ToUpperInvariant() };
            if (part is "Ctrl" or "Alt" or "Shift") { if (!modifiers.Add(part)) return null; }
            else if (key != null || !IsKey(part)) return null;
            else key = part;
        }
        if (key is { Length: 1 } && modifiers.Count == 0) return null;
        string normalized = string.Join('+', new[] { "Ctrl", "Alt", "Shift" }.Where(modifiers.Contains).Concat(key == null ? Array.Empty<string>() : new[] { key }));
        // Reserve common OS/application control chords. This list cannot detect other apps' bindings.
        return normalized is "Alt+F4" or "Ctrl+W" or "Ctrl+Q" or "Ctrl+O" or "Ctrl+J" ? null : normalized.Length > 0 ? normalized : null;
    }
    private static bool IsKey(string key) => key.Length == 1 && (key[0] is >= 'A' and <= 'Z' or >= '0' and <= '9') ||
        key.StartsWith('F') && int.TryParse(key.AsSpan(1), out int number) && number is >= 1 and <= 12;

    public static string? FromVirtualKeys(IEnumerable<int> keys)
    {
        var parts = keys.Select(Token).Where(t => t != null).Distinct().ToArray();
        if (parts.Length == 0 || keys.Any(k => Token(k) == null)) return null;
        return Normalize(string.Join('+', parts));
    }
    public static bool IsModifier(int key) => key is 0x10 or 0x11 or 0x12 or >= 0xA0 and <= 0xA5;
    private static string? Token(int key) => key switch
    {
        0x10 or 0xA0 or 0xA1 => "Shift", 0x11 or 0xA2 or 0xA3 => "Ctrl", 0x12 or 0xA4 or 0xA5 => "Alt",
        >= 0x70 and <= 0x7B => "F" + (key - 0x6F),
        >= 0x41 and <= 0x5A or >= 0x30 and <= 0x39 => ((char)key).ToString(), _ => null
    };
    public static string? Validate(IEnumerable<string?> shortcuts)
    {
        var values = shortcuts.Select(Normalize).ToArray();
        if (values.Any(v => v == null)) return "Choose modifiers, F1–F12, or a modified letter/number. Windows keys and reserved shortcuts are unavailable.";
        var enabled = values.Where(v => v != Disabled).ToArray();
        return enabled.Distinct().Count() != enabled.Length ? "Each enabled wheel needs a different shortcut." : null;
    }
    public static WheelType? Match(AppSettings settings, string? chord)
    {
        if (chord == null || chord == Disabled) return null;
        if (Normalize(settings.ModifierKeyConversion) == chord) return WheelType.Conversions;
        if (Normalize(settings.ModifierKeyTools) == chord) return WheelType.Tools;
        if (Normalize(settings.ModifierKeyActions) == chord) return WheelType.Actions;
        return null;
    }
}

/// <summary>Modifier-only chords fire on release so a partial chord never opens the wrong wheel.</summary>
public sealed class DragShortcutSession
{
    private readonly DragActivationState _drag = new();
    private readonly HashSet<int> _keys = new();
    private bool _armed, _used;
    public void PointerDown(int x, int y) { _drag.PointerDown(x, y); _armed = _used = false; }
    public void PointerMove(int x, int y) => _drag.PointerMove(x, y);
    public void PointerUp() { _drag.PointerUp(); _armed = false; }
    public void Cancel() { _drag.Cancel(); _armed = false; }
    public void Reset() { PointerUp(); _keys.Clear(); _used = false; }
    public WheelType? KeyDown(int key, AppSettings settings)
    {
        if (!_keys.Add(key)) return null;
        if (!_drag.IsDragging) return null;
        _armed = true;
        if (DragShortcuts.IsModifier(key) || _used) return null;
        var result = DragShortcuts.Match(settings, DragShortcuts.FromVirtualKeys(_keys));
        // An extra unsupported key cancels the modifier-only candidate too.
        _used = true;
        return result;
    }
    public WheelType? KeyUp(int key, AppSettings settings)
    {
        WheelType? result = null;
        if (_keys.Contains(key) && _drag.IsDragging && _armed && !_used && _keys.All(DragShortcuts.IsModifier))
        {
            result = DragShortcuts.Match(settings, DragShortcuts.FromVirtualKeys(_keys));
            _used = true;
        }
        _keys.Remove(key);
        if (_keys.Count == 0) { _armed = false; _used = false; }
        return result;
    }
}

