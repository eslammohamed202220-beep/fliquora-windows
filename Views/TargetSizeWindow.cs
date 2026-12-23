using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Fliquora.Core.Converters;
using Fliquora.Core.Models;
using Fliquora.Core.Services;
using Fliquora.Desktop.UI;

namespace Fliquora.Desktop.Views;

public sealed class TargetSizeWindow : Window
{
    private readonly TextBox _size = new() { Text = "500" }, _minimum = new() { Text = "35" };
    private readonly ComboBox _unit = WorkflowForms.Choices(new[] { "KB", "MB" }), _height = WorkflowForms.Choices(new[] { "360", "480", "720", "1080", "2160" }, "1080");
    private readonly Image _preview = new() { Stretch = Stretch.Uniform };
    private readonly TextBlock _details = WorkflowForms.Text("", 12, true), _message = WorkflowForms.Text("", 12);
    private readonly Button _save;
    private readonly string _source;
    private readonly bool _image;
    private CancellationTokenSource? _previewCancellation;
    private int _generation;
    public WheelTarget Result { get; }
    public TargetSizeWindow(IReadOnlyList<string> files, WheelTarget target)
    {
        _source = files[0]; _image = FliquoraCatalog.IsSupportedImage(_source); Result = target.Copy();
        Title = "Fliquora — Compress to target size"; Width = 830; Height = 600; MinWidth = 700; MinHeight = 480; WindowStartupLocation = WindowStartupLocation.CenterOwner; WindowFinish.Attach(this);
        if (!_image) { _size.Text = "20"; _unit.SelectedItem = "MB"; }
        var root = new Grid { Margin = new Thickness(26) }; root.RowDefinitions.Add(new() { Height = GridLength.Auto }); root.RowDefinitions.Add(new()); root.RowDefinitions.Add(new() { Height = GridLength.Auto }); Content = root;
        var header = new StackPanel(); header.Children.Add(WorkflowForms.Text("Make it fit your upload limit.", 24)); header.Children.Add(WorkflowForms.Text(files.Count > 1 ? $"Choose a maximum size for each of {files.Count} copies. Preview shows the first file." : "For example: a photo under 500 KB or a video under 20 MB. Your original is kept.", muted: true)); root.Children.Add(header);
        var body = new Grid(); body.ColumnDefinitions.Add(new()); body.ColumnDefinitions.Add(new() { Width = new GridLength(230) }); Grid.SetRow(body, 1); root.Children.Add(body);
        var surface = new Border { Child = _preview, Padding = new Thickness(12), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 22, 0) }; surface.SetResourceReference(Border.BackgroundProperty, "PanelBrush"); surface.SetResourceReference(Border.BorderBrushProperty, "BorderBrush"); body.Children.Add(surface);
        var options = new StackPanel(); var optionScroll = new ScrollViewer { Content = options, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; Grid.SetColumn(optionScroll, 1); body.Children.Add(optionScroll);
        WorkflowForms.Label(options, "Keep each copy below", _size); WorkflowForms.Label(options, "Size unit", _unit);
        var advanced = new StackPanel();
        if (_image) WorkflowForms.Label(advanced, "Lowest acceptable quality · 10–90", _minimum); else WorkflowForms.Label(advanced, "Maximum video height · no upscaling", _height);
        options.Children.Add(new Expander { Header = "Quality settings", Content = advanced, Margin = new Thickness(0, 0, 0, 12) });
        var update = WorkflowForms.Button("Update preview", async () => await PreviewAsync()); options.Children.Add(update); options.Children.Add(_details);
        options.Children.Add(WorkflowForms.Text(_image ? "Dimensions stay unchanged. JPG/WebP/AVIF keep their format; other images become WebP. Metadata is removed; first frame only. Resize first if a target is too small." : "MP4 output with two-pass encoding. The preview is a source frame; estimated bitrate is not a final quality preview. The complete result is checked against the size limit before saving.", 12, true));
        var footer = new DockPanel { Margin = new Thickness(0, 16, 0, 0) }; Grid.SetRow(footer, 2); root.Children.Add(footer);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(buttons, Dock.Right); footer.Children.Add(buttons); footer.Children.Add(_message);
        buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true, Margin = new Thickness(10, 0, 8, 0) });
        _save = new Button { Content = "Compress copies", IsEnabled = false, IsDefault = true, Style = (Style)FindResource("PrimaryButton") }; buttons.Children.Add(_save); _save.Click += (_, _) => DialogResult = true;
        void Invalidate() { _generation++; _previewCancellation?.Cancel(); _save.IsEnabled = false; _message.Text = "Update the preview to check these settings."; }
        _size.TextChanged += (_, _) => Invalidate(); _minimum.TextChanged += (_, _) => Invalidate(); _unit.SelectionChanged += (_, _) => Invalidate(); _height.SelectionChanged += (_, _) => Invalidate();
        Loaded += async (_, _) => await PreviewAsync(); Closed += (_, _) => { _generation++; _previewCancellation?.Cancel(); };
    }
    private async Task PreviewAsync()
    {
        _previewCancellation?.Cancel(); _previewCancellation = new(); var ct = _previewCancellation.Token; int generation = ++_generation; _save.IsEnabled = false;
        try
        {
            long maximum = WorkflowForms.Bytes(_size, _unit); int minimum = WorkflowForms.Integer(_minimum, "Minimum quality", 10, 90); int height = int.Parse((string)_height.SelectedItem, CultureInfo.InvariantCulture);
            _message.Text = "Checking the first file…";
            if (_image)
            {
                var preview = await TargetSizeConverter.PreviewImageAsync(_source, maximum, minimum, ct);
                if (generation != _generation || !IsLoaded) return;
                _preview.Source = Bitmap(preview.Bytes); _details.Text = $"Actual preview: {preview.Bytes.Length / 1024d:0.#} KB\nQuality: {preview.Quality} / 100\nFormat: {preview.Extension.ToUpperInvariant()}\nOriginal: {preview.OriginalBytes / 1024d:0.#} KB";
            }
            else
            {
                var info = await MediaConverter.ProbeAsync(_source, ct);
                double rate = maximum * 8d * .92 / info.Duration - (info.HasAudio ? 64000 : 0);
                if (!info.HasVideo || info.Duration <= 0 || !double.IsFinite(rate) || rate < 32000) throw new ArgumentException("The target is too small for this video's duration. Increase it or trim the video first.");
                string temporary = Path.Combine(Path.GetTempPath(), "Fliquora-preview-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(temporary);
                try
                {
                    var result = await new MediaConverter().ExecuteAsync(new() { SourceFilePath = _source, OutputDirectory = temporary, Target = new("videoSnapshots", "Frame", "Frame", isTool: true) { MediaStart = Math.Min(info.Duration / 2, 2) } }, ct, null);
                    if (!result.Success) throw new InvalidDataException(result.Message);
                    byte[] frame = await File.ReadAllBytesAsync(result.OutputPath, ct);
                    if (generation != _generation || !IsLoaded) return;
                    _preview.Source = Bitmap(frame); _details.Text = $"Source frame · not compressed preview\nDuration: {info.Duration:0.#} s\nEstimated video budget: {rate / 1000:0} kbps\nAudio: {(info.HasAudio ? "64 kbps" : "none")}\n{(rate < 300000 ? "Low bitrate: visible quality loss is likely." : "Compare the result before sharing.")}";
                }
                finally { try { Directory.Delete(temporary, true); } catch (IOException) { } }
            }
            Result.TargetSizeBytes = maximum; Result.MinimumQuality = minimum; Result.VideoMaxHeight = height;
            _save.IsEnabled = true; _message.Text = "Target checked for the first file. Every output is measured before saving.";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (generation == _generation) _message.Text = ex.Message; }
    }
    internal static BitmapImage Bitmap(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes); var bitmap = new BitmapImage(); bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad; bitmap.StreamSource = stream; bitmap.EndInit(); bitmap.Freeze(); return bitmap;
    }
}
