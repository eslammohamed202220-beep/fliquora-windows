using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;

namespace Fliquora.Desktop.Interop;

internal readonly record struct GlobalPointerEvent(Point Position, bool IsLeftRelease = false, bool IsLeftPress = false);

internal interface IGlobalPointerListener : IDisposable
{
    event Action<GlobalPointerEvent>? PointerObserved;
    bool Start();
    void Stop();
}

/// <summary>Observes button transitions without capturing, suppressing or replaying input.</summary>
internal sealed class GlobalPointerListener : IGlobalPointerListener
{
    private delegate IntPtr HookProcedure(int code, IntPtr message, IntPtr data);
    private readonly HookProcedure _procedure;
    private IntPtr _hook;
    public event Action<GlobalPointerEvent>? PointerObserved;

    public GlobalPointerListener() => _procedure = OnMouseInput;

    public bool Start()
    {
        if (_hook == IntPtr.Zero)
        {
            _hook = SetWindowsHookEx(14, _procedure, GetModuleHandle(null), 0);
            if (_hook == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(), "Click-away dismissal could not be enabled.");
        }
        return (GetAsyncKeyState(0x01) & 0x8000) != 0;
    }

    private IntPtr OnMouseInput(int code, IntPtr message, IntPtr data)
    {
        try
        {
            int kind = (int)message;
            if (code >= 0 && kind is 0x0201 or 0x0202 or 0x0204 or 0x0207 or 0x020B)
            {
                var input = Marshal.PtrToStructure<MouseInput>(data);
                PointerObserved?.Invoke(new(new Point(input.X, input.Y), kind == 0x0202, kind == 0x0201));
            }
        }
        catch (Exception error) { App.LogCrash("Click-away listener", error); }
        return CallNextHookEx(IntPtr.Zero, code, message, data);
    }

    public void Stop()
    {
        if (_hook == IntPtr.Zero) return;
        UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
    }

    public void Dispose() => Stop();

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X, Y;
        public uint MouseData, Flags, Time;
        public UIntPtr ExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int kind, HookProcedure procedure, IntPtr module, uint thread);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? name);
}
