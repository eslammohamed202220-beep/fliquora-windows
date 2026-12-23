using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace Fliquora.Desktop.UI;
public static class ThemeService
{
    public static Brush Brush(string name) => (Brush)Application.Current.FindResource(name);
    public static void Apply(string mode)
    {
        bool light = mode == "Light";
        if (mode == "System")
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            light = key?.GetValue("AppsUseLightTheme") is int value && value == 1;
        }
        var colors = light ? new[] { "#F5F6F8", "#FFFFFF", "#E8ECF1", "#D8DDE5", "#202630", "#5D6978", "#007F75", "#E1F3EF", "#FFFFFF", "#197446", "#AE3232" }
            : new[] { "#171B21", "#21262E", "#2D3440", "#363E49", "#F2F4F7", "#A1ABB9", "#66DED0", "#193A38", "#062824", "#83D8AE", "#FF9F9F" };
        string[] names = { "SurfaceBrush", "PanelBrush", "HoverBrush", "BorderBrush", "TextBrush", "MutedBrush", "AccentBrush", "AccentSoftBrush", "AccentInkBrush", "SuccessBrush", "ErrorBrush" };
        for (int i=0;i<names.Length;i++)
        {
            var color = (Color)ColorConverter.ConvertFromString(colors[i]);
            if (SystemParameters.HighContrast) color = i is 3 or 4 or 5 or 6 or 9 or 10 ? SystemColors.WindowTextColor : SystemColors.WindowColor;
            var brush = new SolidColorBrush(color); brush.Freeze(); Application.Current.Resources[names[i]] = brush;
        }
    }
}
