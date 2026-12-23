using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ImageMagick;
using Fliquora.Core.Converters;
using Fliquora.Core.Models;
using Fliquora.Desktop.UI;

namespace Fliquora.Desktop.Views;

public sealed class ImageAdjustWindow : Window
{
    private readonly IReadOnlyList<string> _files;
    private readonly Image _preview = new() { Stretch = Stretch.Uniform, Margin = new Thickness(20) };
    private readonly TextBlock _metadata = new(), _error = new(), _qualityLabel = new();
    private readonly TextBox _width = new(), _height = new();
    private readonly CheckBox _aspect = new() { Content = "Keep aspect ratio", IsChecked = true };
    private readonly Slider _quality = new() { Minimum = 10, Maximum = 95, Value = 75, TickFrequency = 5, IsSnapToTickEnabled = true };
    private readonly ComboBox _ratio = new();
    private int _sourceWidth, _sourceHeight, _generation;
    private bool _closed;
    public WheelTarget Result { get; private set; }

    public ImageAdjustWindow(IReadOnlyList<string> files, WheelTarget target)
    {
        _files = files;
        Result = new WheelTarget(target.Id, target.Title, target.Name, isTool: true);
        Title = "Fliquora — " + (target.Id == "resize50" ? "Resize images" : target.Id == "cropImage" ? "Crop images" : "Compress images");
        Width = 860; Height = 620; MinWidth = 720; MinHeight = 520; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        WindowFinish.Attach(this);
        var root = new Grid { Margin = new Thickness(26) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); root.RowDefinitions.Add(new RowDefinition()); root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var heading = new StackPanel { Margin = new Thickness(0, 0, 0, 20) };
        heading.Children.Add(new TextBlock { Text = target.Id == "resize50" ? "The right size." : target.Id == "cropImage" ? "A better frame." : "Less weight. Same moment.", FontSize = 25, FontWeight = FontWeights.SemiBold });
        var subtitle = new TextBlock { Text = files.Count > 1 ? $"Previewing the first image · settings apply to {files.Count} images" : Path.GetFileName(files[0]), Margin = new Thickness(0, 8, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        subtitle.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); heading.Children.Add(subtitle); root.Children.Add(heading);
        var body = new Grid(); body.ColumnDefinitions.Add(new ColumnDefinition()); body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(240) }); Grid.SetRow(body, 1); root.Children.Add(body);
        var surface = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 22, 0), Child = _preview };
        surface.SetResourceReference(Border.BackgroundProperty, "PanelBrush"); surface.SetResourceReference(Border.BorderBrushProperty, "BorderBrush"); body.Children.Add(surface);
        var options = new StackPanel { Margin = new Thickness(0, 10, 0, 0) }; Grid.SetColumn(options, 1); body.Children.Add(options);
        options.Children.Add(new TextBlock { Text = "OUTPUT", FontSize = 11, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 20) });
        if (target.Id == "resize50")
        {
            AddLabel(options, "Width (px)"); options.Children.Add(_width); AddLabel(options, "Height (px)"); options.Children.Add(_height); options.Children.Add(_aspect);
            _width.LostFocus += async (_, _) => { if (_aspect.IsChecked == true && int.TryParse(_width.Text, out int w) && _sourceWidth > 0) _height.Text = Math.Max(1, (int)Math.Round(w * (double)_sourceHeight / _sourceWidth)).ToString(); await PreviewAsync(); };
            _height.LostFocus += async (_, _) => { if (_aspect.IsChecked == true && int.TryParse(_height.Text, out int h) && _sourceHeight > 0) _width.Text = Math.Max(1, (int)Math.Round(h * (double)_sourceWidth / _sourceHeight)).ToString(); await PreviewAsync(); };
        }
        else if (target.Id == "cropImage")
        {
            AddLabel(options, "Aspect ratio");
            foreach (string label in new[] { "Square · 1:1", "Photo · 4:3", "Wide · 16:9", "Portrait · 3:4" }) _ratio.Items.Add(new ComboBoxItem { Content = label });
            _ratio.SelectedIndex = 0; options.Children.Add(_ratio); _ratio.SelectionChanged += async (_, _) => await PreviewAsync();
            var note = new TextBlock { Text = "A centered crop. The preview shows the exact frame that will be saved.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 16, 0, 0), FontSize = 12 }; note.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); options.Children.Add(note);
        }
        else
        {
            _qualityLabel.Text = "Quality · 75%"; options.Children.Add(_qualityLabel); _quality.Margin = new Thickness(0, 16, 0, 12); options.Children.Add(_quality);
            _quality.ValueChanged += (_, _) => _qualityLabel.Text = $"Quality · {_quality.Value:0}%";
            _quality.PreviewMouseLeftButtonUp += async (_, _) => await PreviewAsync();
            _quality.PreviewKeyUp += async (_, _) => await PreviewAsync();
            var note = new TextBlock { Text = "JPEG, WebP and AVIF keep their format. Other images become WebP. Dimensions stay unchanged.", TextWrapping = TextWrapping.Wrap, FontSize = 12 }; note.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); options.Children.Add(note);
        }
        _metadata.Margin = new Thickness(0, 24, 0, 0); _metadata.TextWrapping = TextWrapping.Wrap; _metadata.FontSize = 12; _metadata.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); options.Children.Add(_metadata);
        var footer = new Grid { Margin = new Thickness(0, 22, 0, 0) }; footer.ColumnDefinitions.Add(new ColumnDefinition()); footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); Grid.SetRow(footer, 2); root.Children.Add(footer);
        _error.TextWrapping = TextWrapping.Wrap; _error.SetResourceReference(TextBlock.ForegroundProperty, "ErrorBrush"); _error.Margin = new Thickness(0, 0, 12, 0); footer.Children.Add(_error);
        var cancel = new Button { Content = "Cancel", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) }; Grid.SetColumn(cancel, 1); footer.Children.Add(cancel);
        var apply = new Button { Content = files.Count > 1 ? $"Apply to {files.Count} images" : "Save a copy", Style = (Style)FindResource("PrimaryButton"), IsDefault = true }; Grid.SetColumn(apply, 2); footer.Children.Add(apply);
        apply.Click += (_, _) => { if (ReadOptions()) DialogResult = true; };
        Content = root;
        Closed += (_, _) => { _closed = true; _generation++; };
        Loaded += async (_, _) =>
        {
            try
            {
                var dimensions = await Task.Run(() => { using var image = ImageConverter.ReadImage(files[0]); image.AutoOrient(); return ((int)image.Width, (int)image.Height); });
                _sourceWidth = dimensions.Item1; _sourceHeight = dimensions.Item2;
                _width.Text = Math.Max(1, _sourceWidth / 2).ToString(); _height.Text = Math.Max(1, _sourceHeight / 2).ToString();
                await PreviewAsync();
            }
            catch (Exception ex) { _error.Text = ex.Message; }
        };
    }

    private static void AddLabel(Panel panel, string text) => panel.Children.Add(new TextBlock { Text = text, Margin = new Thickness(0, 12, 0, 7) });
    private bool ReadOptions()
    {
        _error.Text = "";
        if (Result.Id == "resize50")
        {
            if (!int.TryParse(_width.Text, out int w) || !int.TryParse(_height.Text, out int h) || w < 1 || h < 1 || w > 20000 || h > 20000 || (long)w * h > 100000000)
            { _error.Text = "Enter dimensions from 1–20,000 px, up to 100 megapixels."; return false; }
            Result.ImageWidth = w; Result.ImageHeight = h;
            Result.KeepAspectRatio = _aspect.IsChecked == true;
        }
        Result.ImageQuality = (int)_quality.Value;
        Result.CropAspect = _ratio.SelectedIndex switch { 1 => 4d / 3, 2 => 16d / 9, 3 => 3d / 4, _ => 1 };
        return true;
    }

    private async Task PreviewAsync()
    {
        if (_sourceWidth == 0 || !ReadOptions()) return;
        int generation = ++_generation;
        var options = new WheelTarget(Result.Id, "", "", isTool: true) { ImageWidth = Result.ImageWidth, ImageHeight = Result.ImageHeight, KeepAspectRatio = Result.KeepAspectRatio, ImageQuality = Result.ImageQuality, CropAspect = Result.CropAspect };
        _metadata.Text = "Updating preview…";
        try
        {
            var preview = await Task.Run(() =>
            {
                using var image = ImageConverter.ReadImage(_files[0]); image.AutoOrient();
                string extension = Path.GetExtension(_files[0]).TrimStart('.').ToLowerInvariant();
                if (options.Id == "resize50") image.Resize(new MagickGeometry((uint)options.ImageWidth!.Value, (uint)options.ImageHeight!.Value) { IgnoreAspectRatio = !options.KeepAspectRatio });
                else if (options.Id == "cropImage")
                {
                    uint w = Math.Max(1, Math.Min(image.Width, (uint)(image.Height * options.CropAspect))), h = Math.Max(1, Math.Min(image.Height, (uint)(w / options.CropAspect)));
                    image.Crop(new MagickGeometry((int)((image.Width - w) / 2), (int)((image.Height - h) / 2), w, h)); image.ResetPage();
                }
                else { image.Quality = (uint)options.ImageQuality; if (extension is not ("jpg" or "jpeg" or "avif" or "webp")) extension = "webp"; }
                if (extension == "heic") extension = "png";
                byte[] encoded = image.ToByteArray(ImageConverter.FormatFor(extension) ?? MagickFormat.Png);
                using var rendered = new MagickImage(encoded);
                rendered.Thumbnail(640, 640);
                using var memory = new MemoryStream(rendered.ToByteArray(MagickFormat.Png));
                var bitmap = new BitmapImage(); bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad; bitmap.DecodePixelWidth = 640; bitmap.StreamSource = memory; bitmap.EndInit(); bitmap.Freeze();
                return (bitmap, image.Width, image.Height, encoded.Length, extension);
            });
            if (_closed || generation != _generation) return;
            _preview.Source = preview.bitmap;
            _metadata.Text = $"{preview.Width} × {preview.Height} px\n{FileDetails.Size(preview.Length)} · {preview.extension.ToUpperInvariant()}\nOriginal: {FileDetails.Size(new FileInfo(_files[0]).Length)}";
        }
        catch (Exception ex) { if (!_closed && generation == _generation) { _error.Text = ex.Message; _metadata.Text = "Preview unavailable"; } }
    }
}

