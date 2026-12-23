using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Fliquora.Desktop.UI;
using VectorIcon = Fliquora.Desktop.UI.Icon;

namespace Fliquora.Desktop.Views;
public partial class FloatShelfWindow : Window
{
    private readonly Dictionary<string, Border> _items = new(StringComparer.OrdinalIgnoreCase);
    public FloatShelfWindow()
    {
        InitializeComponent();
        Style = (Style)FindResource(typeof(Window));
        if (Environment.GetCommandLineArgs().Contains("--preview")) ShowInTaskbar = true;
        Left = SystemParameters.WorkArea.Right - Width - 16; Top = SystemParameters.WorkArea.Top + 80;
    }
    public async void AddFile(string path)
    {
        if (_items.ContainsKey(path) || (!File.Exists(path) && !Directory.Exists(path))) return;
        var row = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(10), Margin = new Thickness(0, 0, 0, 7), BorderThickness = new Thickness(1), ToolTip = path };
        row.SetResourceReference(Border.BackgroundProperty, "PanelBrush"); row.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) }); grid.ColumnDefinitions.Add(new ColumnDefinition()); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
        var preview = new Grid { Width = 30, Height = 34, VerticalAlignment = VerticalAlignment.Center };
        var glyph = new VectorIcon { Kind = Directory.Exists(path) ? "folder" : "file", Width = 25, Height = 25 }; glyph.SetResourceReference(VectorIcon.StrokeProperty, "AccentBrush"); preview.Children.Add(glyph); grid.Children.Add(preview);
        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 5, 0) };
        info.Children.Add(new TextBlock { Text = Path.GetFileName(path), FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        string details;
        try { details = Directory.Exists(path) ? "Folder" : FileDetails.Size(new FileInfo(path).Length) + " · " + Path.GetExtension(path).TrimStart('.').ToUpperInvariant(); }
        catch { details = "Unavailable"; }
        var meta = new TextBlock { Text = details, FontSize = 11, Margin = new Thickness(0, 5, 0, 0) }; meta.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); info.Children.Add(meta); Grid.SetColumn(info, 1); grid.Children.Add(info);
        var remove = new Button { Style = (Style)FindResource("IconButton"), Width = 26, Height = 28, Padding = new Thickness(6), ToolTip = "Remove from shelf" };
        var close = new VectorIcon { Kind = "close" }; close.SetResourceReference(VectorIcon.StrokeProperty, "MutedBrush"); remove.Content = close; Grid.SetColumn(remove, 2); grid.Children.Add(remove);
        System.Windows.Automation.AutomationProperties.SetName(remove, "Remove " + Path.GetFileName(path));
        remove.Click += (_, _) => { _items.Remove(path); FilesPanel.Children.Remove(row); UpdateCount(); };
        Point start = default; bool pressed = false;
        row.PreviewMouseLeftButtonDown += (_, e) => { start = e.GetPosition(row); pressed = true; };
        row.MouseLeftButtonUp += (_, _) => pressed = false;
        row.MouseMove += (_, e) =>
        {
            var p = e.GetPosition(row);
            if (pressed && e.LeftButton == MouseButtonState.Pressed && (Math.Abs(p.X - start.X) > SystemParameters.MinimumHorizontalDragDistance || Math.Abs(p.Y - start.Y) > SystemParameters.MinimumVerticalDragDistance))
            { pressed = false; DragDrop.DoDragDrop(row, new DataObject(DataFormats.FileDrop, new[] { path }), DragDropEffects.Copy); }
        };
        row.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true }); } catch { } };
        row.Child = grid; _items.Add(path, row); FilesPanel.Children.Add(row); UpdateCount();
        if (!IsVisible) Show();
        var thumbnail = await ThumbnailService.LoadAsync(path);
        if (thumbnail != null && _items.ContainsKey(path)) { preview.Children.Clear(); preview.Children.Add(new Image { Source = thumbnail, Stretch = Stretch.UniformToFill }); }
    }
    private void UpdateCount() { CountText.Text = _items.Count == 0 ? "No files" : $"{_items.Count} file{(_items.Count == 1 ? "" : "s")}"; EmptyPanel.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed; ClearButton.IsEnabled = _items.Count > 0; }
    private void Shelf_DragOver(object sender, DragEventArgs e) { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; }
    private void Shelf_Drop(object sender, DragEventArgs e) { e.Handled = true; if (e.Data.GetData(DataFormats.FileDrop) is string[] files) foreach (var path in files) AddFile(path); }
    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) { if (e.LeftButton == MouseButtonState.Pressed) DragMove(); }
    private void Pin_Click(object sender, RoutedEventArgs e) { Topmost = !Topmost; PinButton.ToolTip = Topmost ? "Keep above other windows: on" : "Keep above other windows: off"; PinButton.Opacity = Topmost ? 1 : 0.5; }
    private void Close_Click(object sender, RoutedEventArgs e) => Hide();
    private void Clear_Click(object sender, RoutedEventArgs e) { _items.Clear(); FilesPanel.Children.Clear(); UpdateCount(); }
}

