using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Fliquora.Desktop.UI;
public static class WindowFinish
{
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr handle, int attribute, ref int value, int size);
    public static void Attach(Window window)
    {
        window.Style ??= Application.Current.FindResource(typeof(Window)) as Style;
        window.SourceInitialized += (_, _) =>
        {
            try
            {
                var handle = new WindowInteropHelper(window).Handle;
                int dark = ((SolidColorBrush)ThemeService.Brush("SurfaceBrush")).Color.R < 128 ? 1 : 0;
                DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));
                int rounded = 2; DwmSetWindowAttribute(handle, 33, ref rounded, sizeof(int));
            }
            catch { }
        };
    }
}
