using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Fliquora.Desktop.UI;
public static class ScreenPlacement
{
    [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public int Size; public Rect Monitor, Work; public uint Flags; }
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Point point, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int kind, out uint x, out uint y);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    public static void FitAndCenter(Window window)
    {
        var handle=new WindowInteropHelper(window).EnsureHandle();
        var monitor=MonitorFromWindow(handle,2);
        var info=new MonitorInfo{Size=Marshal.SizeOf<MonitorInfo>()};
        if(!GetMonitorInfo(monitor,ref info))return;
        double scale=Math.Max(96,GetDpiForWindow(handle))/96d;
        int inset=(int)Math.Round(16*scale);
        double availableWidth=Math.Max(1,info.Work.Right-info.Work.Left-2*inset)/scale;
        double availableHeight=Math.Max(1,info.Work.Bottom-info.Work.Top-2*inset)/scale;
        window.MinWidth=Math.Min(window.MinWidth,availableWidth);window.MinHeight=Math.Min(window.MinHeight,availableHeight);
        window.MaxWidth=Math.Min(window.MaxWidth,availableWidth);window.MaxHeight=Math.Min(window.MaxHeight,availableHeight);
        window.Width=Math.Min(window.Width,availableWidth);window.Height=Math.Min(window.Height,availableHeight);
        int width=(int)Math.Round(window.Width*scale),height=(int)Math.Round(window.Height*scale);
        SetWindowPos(handle,IntPtr.Zero,info.Work.Left+(info.Work.Right-info.Work.Left-width)/2,
            info.Work.Top+(info.Work.Bottom-info.Work.Top-height)/2,width,height,0x0014);
    }
    public static void NearCursor(Window window, double anchorX, double anchorY)
    {
        GetCursorPos(out var cursor);
        var monitor = MonitorFromPoint(cursor, 2);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref info)) return;
        double scale = 1;
        try { if (GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0) scale = dpi / 96d; } catch { }
        int width = (int)Math.Round(window.Width * scale), height = (int)Math.Round(window.Height * scale);
        int x = Math.Clamp(cursor.X - (int)(anchorX * scale), info.Work.Left + 8, Math.Max(info.Work.Left + 8, info.Work.Right-width-8));
        int y = Math.Clamp(cursor.Y - (int)(anchorY * scale), info.Work.Top + 8, Math.Max(info.Work.Top + 8, info.Work.Bottom-height-8));
        SetWindowPos(new WindowInteropHelper(window).EnsureHandle(), IntPtr.Zero, x, y, width, height, 0x0014);
    }
    public static void PlacePractice(Window wheel, Window coach, FrameworkElement wheelLayout)
    {
        GetCursorPos(out var cursor); var monitor = MonitorFromPoint(cursor, 2);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() }; if (!GetMonitorInfo(monitor, ref info)) return;
        double dpiScale = 1; try { if (GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0) dpiScale = dpi / 96d; } catch { }
        double width = (info.Work.Right - info.Work.Left) / dpiScale - 24, height = (info.Work.Bottom - info.Work.Top) / dpiScale - 24;
        double coachWidth = Math.Min(340, Math.Max(260, width * .43));
        double scale = Math.Clamp(Math.Min((width - coachWidth - 12) / 464, height / 568), .25, 1);
        wheelLayout.Width = 464; wheelLayout.Height = 568; wheelLayout.LayoutTransform = new System.Windows.Media.ScaleTransform(scale, scale);
        wheel.Width = 464 * scale; wheel.Height = 568 * scale; coach.MinHeight = Math.Min(coach.MinHeight, height); coach.MinWidth = Math.Min(coach.MinWidth, coachWidth);
        coach.Width = coachWidth; coach.Height = Math.Min(530, height);
        double combined = wheel.Width + 12 + coach.Width;
        int left = info.Work.Left + (int)Math.Round(((info.Work.Right - info.Work.Left) / dpiScale - combined) / 2 * dpiScale);
        int wheelTop = info.Work.Top + (int)Math.Round(((info.Work.Bottom - info.Work.Top) / dpiScale - wheel.Height) / 2 * dpiScale);
        int coachTop = info.Work.Top + (int)Math.Round(((info.Work.Bottom - info.Work.Top) / dpiScale - coach.Height) / 2 * dpiScale);
        SetWindowPos(new WindowInteropHelper(wheel).EnsureHandle(), IntPtr.Zero, left, wheelTop, (int)Math.Round(wheel.Width * dpiScale), (int)Math.Round(wheel.Height * dpiScale), 0x0014);
        SetWindowPos(new WindowInteropHelper(coach).EnsureHandle(), IntPtr.Zero, left + (int)Math.Round((wheel.Width + 12) * dpiScale), coachTop,
            (int)Math.Round(coach.Width * dpiScale), (int)Math.Round(coach.Height * dpiScale), 0x0014);
    }
}
