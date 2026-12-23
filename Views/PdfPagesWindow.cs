using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Fliquora.Core.Converters;
using Fliquora.Desktop.UI;

namespace Fliquora.Desktop.Views;

public sealed class PdfPagesWindow : Window
{
    private sealed class PageItem { public int Number; public bool Included = true; public BitmapSource? Thumbnail; }
    private readonly List<PageItem> _pages;
    private readonly WrapPanel _cards = new();
    private readonly TextBox _selection = new();
    private readonly TextBlock _error = new();
    private readonly CancellationTokenSource _stop = new();
    public string Selection { get; private set; } = "";

    public PdfPagesWindow(int count, string? sourcePath = null)
    {
        Title = "Fliquora — PDF pages"; Width = 780; Height = 650; MinWidth = 640; MinHeight = 500; WindowStartupLocation = WindowStartupLocation.CenterOwner; WindowFinish.Attach(this);
        _pages = Enumerable.Range(1, count).Select(n => new PageItem { Number = n }).ToList();
        var root = new Grid { Margin = new Thickness(26) }; root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); root.RowDefinitions.Add(new RowDefinition()); root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var header = new StackPanel { Margin = new Thickness(0, 0, 0, 20) };
        header.Children.Add(new TextBlock { Text = "Every page, in its place.", FontSize = 25, FontWeight = FontWeights.SemiBold });
        var hint = new TextBlock { Text = $"{count} pages · uncheck to exclude · use arrows to reorder", FontSize = 12, Margin = new Thickness(0, 8, 0, 0) }; hint.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); header.Children.Add(hint); root.Children.Add(header);
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = _cards }; Grid.SetRow(scroll, 1); root.Children.Add(scroll);
        var entry = new StackPanel { Margin = new Thickness(0, 18, 0, 0) }; Grid.SetRow(entry, 2); root.Children.Add(entry);
        entry.Children.Add(new TextBlock { Text = "Or enter page order / ranges", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        _selection.ToolTip = "Example: 3,1,4-6. Pages not listed will be omitted."; entry.Children.Add(_selection);
        var footer = new Grid { Margin = new Thickness(0, 18, 0, 0) }; footer.ColumnDefinitions.Add(new ColumnDefinition()); footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); Grid.SetRow(footer, 3); root.Children.Add(footer);
        _error.FontSize = 12; _error.SetResourceReference(TextBlock.ForegroundProperty, "ErrorBrush"); _error.TextWrapping = TextWrapping.Wrap; _error.Margin = new Thickness(0, 0, 12, 0); footer.Children.Add(_error);
        var cancel = new Button { Content = "Cancel", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) }; Grid.SetColumn(cancel, 1); footer.Children.Add(cancel);
        var save = new Button { Content = "Create PDF copy", IsDefault = true, Style = (Style)FindResource("PrimaryButton") }; Grid.SetColumn(save, 2); footer.Children.Add(save);
        save.Click += (_, _) => { try { PdfConverter.ParsePages(_selection.Text, count); Selection = _selection.Text; DialogResult = true; } catch (ArgumentException ex) { _error.Text = ex.Message; } };
        Content = root; DrawCards();
        Closed += (_, _) => _stop.Cancel();
        if (sourcePath != null) Loaded += async (_, _) => await LoadThumbnails(sourcePath);
    }

    private void DrawCards()
    {
        _cards.Children.Clear();
        // Large documents retain full range input while the first 60 pages get visual controls.
        foreach (var page in _pages.Take(60))
        {
            var card = new Border { Width = 150, Margin = new Thickness(0, 0, 12, 12), Padding = new Thickness(10), CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1) }; card.SetResourceReference(Border.BackgroundProperty, "PanelBrush"); card.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            var stack = new StackPanel(); card.Child = stack;
            var preview = new Border { Height = 150, Background = Brushes.White, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 0, 10), Child = page.Thumbnail == null ? new TextBlock { Text = page.Number.ToString(), Foreground = Brushes.Gray, FontSize = 24, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } : new Image { Source = page.Thumbnail, Stretch = Stretch.Uniform } }; stack.Children.Add(preview);
            var row = new Grid(); row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); stack.Children.Add(row);
            var check = new CheckBox { Content = $"Page {page.Number}", IsChecked = page.Included, Margin = new Thickness(0), VerticalAlignment = VerticalAlignment.Center, FontSize = 11.5 }; row.Children.Add(check);
            check.Style = new Style(typeof(CheckBox));
            check.SetResourceReference(Control.ForegroundProperty, "TextBrush");
            check.Checked += (_, _) => { page.Included = true; UpdateSelection(); }; check.Unchecked += (_, _) => { page.Included = false; UpdateSelection(); };
            foreach (int direction in new[] { -1, 1 })
            {
                var arrow = new Button { Content = direction < 0 ? "‹" : "›", Width = 24, Padding = new Thickness(2), Margin = new Thickness(3, 0, 0, 0), ToolTip = direction < 0 ? "Move earlier" : "Move later" }; Grid.SetColumn(arrow, direction < 0 ? 1 : 2); row.Children.Add(arrow);
                arrow.IsEnabled = direction < 0 ? _pages.IndexOf(page) > 0 : _pages.IndexOf(page) < _pages.Count - 1;
                System.Windows.Automation.AutomationProperties.SetName(arrow, $"Move page {page.Number} " + (direction < 0 ? "earlier" : "later"));
                arrow.Click += (_, _) => { int index = _pages.IndexOf(page), destination = index + direction; if (destination < 0 || destination >= _pages.Count) return; (_pages[index], _pages[destination]) = (_pages[destination], _pages[index]); DrawCards(); };
            }
            _cards.Children.Add(card);
        }
        if (_pages.Count > 60) _cards.Children.Add(new TextBlock { Text = "Showing the first 60 pages. Use the range field below for the full document.", TextWrapping = TextWrapping.Wrap, Width = 300, Margin = new Thickness(12) });
        UpdateSelection();
    }

    private void UpdateSelection() => _selection.Text = string.Join(",", _pages.Where(p => p.Included).Select(p => p.Number));

    private async Task LoadThumbnails(string path)
    {
        foreach (var page in _pages.Take(60).ToArray())
        {
            if (_stop.IsCancellationRequested) return;
            try
            {
                page.Thumbnail = await Task.Run(() =>
                {
                    using var stream = File.OpenRead(path);
                    using var bitmap = PDFtoImage.Conversion.ToImage(stream, page: page.Number - 1, options: new(Dpi: 28));
                    using var data = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 80);
                    using var memory = new MemoryStream(data.ToArray());
                    var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.DecodePixelWidth = 150; image.StreamSource = memory; image.EndInit(); image.Freeze(); return image;
                });
                if (_stop.IsCancellationRequested) return;
                string entry = _selection.Text;
                DrawCards();
                _selection.Text = entry;
            }
            catch { }
        }
    }
}

