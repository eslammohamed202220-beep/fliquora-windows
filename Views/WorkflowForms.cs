using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Fliquora.Desktop.UI;

namespace Fliquora.Desktop.Views;

internal static class WorkflowForms
{
    public static TextBlock Text(string text, double size = 13, bool muted = false)
    {
        var block = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
        if (muted) block.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        return block;
    }
    public static Button Button(string text, Action action, bool primary = false)
    {
        var button = new Button { Content = text, Margin = new Thickness(0, 0, 8, 8), HorizontalAlignment = HorizontalAlignment.Left, MinHeight = 36 };
        if (primary) button.SetResourceReference(FrameworkElement.StyleProperty, "PrimaryButton");
        button.Click += (_, _) => action(); return button;
    }
    public static Border Card(UIElement content, bool accent = false)
    {
        var card = new Border { Child = content, Padding = new Thickness(18), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 12) };
        card.SetResourceReference(Border.BackgroundProperty, accent ? "AccentSoftBrush" : "PanelBrush"); card.SetResourceReference(Border.BorderBrushProperty, "BorderBrush"); return card;
    }
    public static void Label(Panel panel, string text, FrameworkElement input)
    {
        panel.Children.Add(Text(text, 12, true)); input.Margin = new Thickness(0, 0, 0, 16); panel.Children.Add(input);
    }
    public static ComboBox Choices(IEnumerable<string> values, string? selected = null)
    {
        var combo = new ComboBox(); foreach (string value in values) combo.Items.Add(value);
        combo.SelectedItem = selected; if (combo.SelectedIndex < 0 && combo.Items.Count > 0) combo.SelectedIndex = 0; return combo;
    }
    public static Window Dialog(string title, out StackPanel content, out TextBlock error, out Button save, string saveLabel = "Save", double width = 520)
    {
        var window = new Window { Title = "Fliquora — " + title, Width = width, Height = 620, MinWidth = 440, MinHeight = 430, MaxHeight = 820, MaxWidth = 820, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        WindowFinish.Attach(window);
        window.SourceInitialized += (_, _) => ScreenPlacement.FitAndCenter(window);
        var root = new Grid { Margin = new Thickness(24) }; root.RowDefinitions.Add(new() { Height = GridLength.Auto }); root.RowDefinitions.Add(new()); root.RowDefinitions.Add(new() { Height = GridLength.Auto }); window.Content = root;
        var heading = Text(title, 24); heading.FontWeight = FontWeights.SemiBold; root.Children.Add(heading);
        content = new StackPanel { Margin = new Thickness(0, 16, 8, 0) }; var scroll = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; Grid.SetRow(scroll, 1); root.Children.Add(scroll);
        var footer = new StackPanel { Margin = new Thickness(0, 16, 0, 0) }; Grid.SetRow(footer, 2); root.Children.Add(footer);
        error = Text("", 12); error.SetResourceReference(TextBlock.ForegroundProperty, "ErrorBrush"); footer.Children.Add(error);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; footer.Children.Add(buttons);
        buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) });
        save = new Button { Content = saveLabel, IsDefault = true }; save.SetResourceReference(FrameworkElement.StyleProperty, "PrimaryButton"); buttons.Children.Add(save);
        return window;
    }
    public static int Integer(TextBox text, string name, int minimum, int maximum)
    {
        if (!int.TryParse(text.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) || value < minimum || value > maximum) throw new ArgumentException($"{name} must be {minimum}–{maximum}."); return value;
    }
    public static long Bytes(TextBox size, ComboBox unit)
    {
        if (!double.TryParse(size.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) || !double.IsFinite(number) || number <= 0) throw new ArgumentException("Enter a positive target size using a decimal point.");
        double bytes = number * ((string?)unit.SelectedItem == "MB" ? 1048576 : 1024);
        if (bytes > long.MaxValue) throw new ArgumentException("The target is too large.");
        long result = (long)bytes; Fliquora.Core.Converters.TargetSizeConverter.ValidateSize(result); return result;
    }
}
