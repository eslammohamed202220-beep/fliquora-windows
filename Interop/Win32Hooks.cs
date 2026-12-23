using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using Fliquora.Core.Models;

namespace Fliquora.Desktop.Interop;

public class Win32Hooks : IDisposable
{
    private readonly AppSettings _settings;
    public Win32Hooks(AppSettings? settings = null) => _settings = settings ?? new AppSettings();
    private const int WH_MOUSE_LL = 14;
    private const int WH_KEYBOARD_LL = 13;

    private const int WM_LBUTTONDOWN = 0x0201;
    private const int WM_LBUTTONUP = 0x0202;
    private const int WM_MOUSEMOVE = 0x0200;

    private const int WM_KEYDOWN = 0x0100;
    private const int WM_KEYUP = 0x0101;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int WM_SYSKEYUP = 0x0105;

    private const int VK_SHIFT = 0x10;
    private const int VK_CONTROL = 0x11;
    private const int VK_MENU = 0x12; // Alt
    private const int VK_ESCAPE = 0x1B;

    private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

    private HookProc? _mouseProc;
    private HookProc? _keyboardProc;
    private IntPtr _mouseHook = IntPtr.Zero;
    private IntPtr _keyboardHook = IntPtr.Zero;

    private readonly Fliquora.Core.Services.DragShortcutSession _gesture = new();

    public event Action<WheelType, Point>? WheelTriggered;
    public event Action? WheelDismissed;

    public bool IsHookActive => _keyboardHook != IntPtr.Zero;

    public void Start()
    {
        if (IsHookActive) return;

        _mouseProc = MouseHookCallback;
        _keyboardProc = KeyboardHookCallback;

        using var curProcess = Process.GetCurrentProcess();
        using var curModule = curProcess.MainModule;
        IntPtr hMod = GetModuleHandle(curModule?.ModuleName);

        _mouseHook = SetWindowsHookEx(WH_MOUSE_LL, _mouseProc, hMod, 0);
        int mouseErr = Marshal.GetLastWin32Error();

        _keyboardHook = SetWindowsHookEx(WH_KEYBOARD_LL, _keyboardProc, hMod, 0);
        int kbErr = Marshal.GetLastWin32Error();
        if (_mouseHook == IntPtr.Zero || _keyboardHook == IntPtr.Zero)
        { int error = _mouseHook == IntPtr.Zero ? mouseErr : kbErr; Stop(); throw new System.ComponentModel.Win32Exception(error, "Global drag shortcuts could not be registered. Use the tray or Explorer context menu."); }

        App.LogTrace($"Win32Hooks.Start: MouseHook={_mouseHook} (Err={mouseErr}), KeyboardHook={_keyboardHook} (Err={kbErr})");
    }

    public void Stop()
    {
        if (_mouseHook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_mouseHook);
            _mouseHook = IntPtr.Zero;
        }

        if (_keyboardHook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_keyboardHook);
            _keyboardHook = IntPtr.Zero;
        }

        _gesture.Reset();

        App.LogTrace("Win32Hooks.Stop: Hooks unhooked.");
    }

    private IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var input = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
            int message = (int)wParam;
            if (message == WM_LBUTTONDOWN) _gesture.PointerDown(input.pt.X, input.pt.Y);
            else if (message == WM_MOUSEMOVE) _gesture.PointerMove(input.pt.X, input.pt.Y);
            else if (message == WM_LBUTTONUP) _gesture.PointerUp();
        }
        return CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    private IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            int message = (int)wParam, key = Marshal.ReadInt32(lParam);
            WheelType? mode = null;
            if (message is WM_KEYUP or WM_SYSKEYUP)
            {
                mode = _gesture.KeyUp(key, _settings);
            }
            else if (message is WM_KEYDOWN or WM_SYSKEYDOWN)
            {
                if (key == VK_ESCAPE) { _gesture.Cancel(); WheelDismissed?.Invoke(); }
                else mode = _gesture.KeyDown(key, _settings);
            }
            if (mode.HasValue && (GetAsyncKeyState(0x01) & 0x8000) != 0)
            {
                GetCursorPos(out POINT cursor);
                // These hooks never swallow source-application key input or obtain its drag data.
                WheelTriggered?.Invoke(mode.Value, new Point(cursor.X, cursor.Y));
            }
        }
        return CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
    }
    public static bool IsExplorerOrDesktop()
    {
        try
        {
            // 1. Check Foreground Window
            IntPtr fg = GetForegroundWindow();
            if (fg != IntPtr.Zero)
            {
                var sb = new StringBuilder(256);
                GetClassName(fg, sb, 256);
                string cls = sb.ToString();

                if (cls is "CabinetWClass" or "ExploreWClass" or "Progman" or "WorkerW" or "Shell_TrayWnd" or "SHELLDLL_DefView" or "DirectUIHWND")
                {
                    return true;
                }

                try
                {
                    GetWindowThreadProcessId(fg, out uint fgPid);
                    if (fgPid != 0)
                    {
                        using var proc = Process.GetProcessById((int)fgPid);
                        if (proc.ProcessName.Equals("explorer", StringComparison.OrdinalIgnoreCase))
                        {
                            return true;
                        }
                    }
                }
                catch { }
            }

            // 2. Check Window Under Cursor
            if (GetCursorPos(out POINT cursor))
            {
                IntPtr hWndUnderMouse = WindowFromPoint(cursor);
                if (hWndUnderMouse != IntPtr.Zero)
                {
                    var sb = new StringBuilder(256);
                    GetClassName(hWndUnderMouse, sb, 256);
                    string cls = sb.ToString();

                    if (cls is "CabinetWClass" or "ExploreWClass" or "Progman" or "WorkerW" or "Shell_TrayWnd" or "SHELLDLL_DefView" or "DirectUIHWND")
                    {
                        return true;
                    }

                    try
                    {
                        GetWindowThreadProcessId(hWndUnderMouse, out uint pid);
                        if (pid != 0)
                        {
                            using var proc = Process.GetProcessById((int)pid);
                            if (proc.ProcessName.Equals("explorer", StringComparison.OrdinalIgnoreCase))
                            {
                                return true;
                            }
                        }
                    }
                    catch { }
                }
            }
        }
        catch { }

        return false;
    }

    public static double GetDpiScale()
    {
        try
        {
            uint dpi = GetDpiForSystem();
            return dpi > 0 ? (dpi / 96.0) : 1.0;
        }
        catch
        {
            return 1.0;
        }
    }

    public void Dispose()
    {
        Stop();
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSLLHOOKSTRUCT
    {
        public POINT pt;
        public uint mouseData;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForSystem();

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    public static extern IntPtr WindowFromPoint(POINT Point);

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
}


