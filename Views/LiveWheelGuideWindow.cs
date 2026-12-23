using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Fliquora.Desktop.UI;

namespace Fliquora.Desktop.Views;

/// <summary>A coach beside the real wheel; its tile supplies a real local CF_HDROP drag.</summary>
public sealed class LiveWheelGuideWindow : Window
{
    private readonly string _source;
    private readonly TextBlock _heading = WorkflowForms.Text("1. Start with this sample photo", 22);
    private readonly TextBlock _instruction = WorkflowForms.Text("", 14);
    private readonly TextBlock _status = WorkflowForms.Text("", 12, true);
    private readonly Button _watch, _openWheel, _result, _repeat, _own, _actions;
    private readonly FrameworkElement _tile;
    private Point _dragStart;
    private string? _output;
    public bool IsDragging { get; private set; }
    public event Action? ShowWheelRequested, WatchRequested, UseOwnFilesRequested, ActionsRequested;
    public LiveWheelGuideWindow(string source, string shortcut)
    {
        _source = source; Title = "Fliquora — Try the real wheel"; Width = 340; Height = 530; MinWidth = 285; MinHeight = 410;
        Topmost = true; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.Manual; WindowFinish.Attach(this);
        var root = new Grid { Margin = new Thickness(20) }; root.RowDefinitions.Add(new() { Height = GridLength.Auto }); root.RowDefinitions.Add(new()); root.RowDefinitions.Add(new() { Height = GridLength.Auto }); Content = root;
        root.Children.Add(WorkflowForms.Text("PRACTICE · REAL FILE, REAL CONVERSION", 11, true));
        var body = new StackPanel(); var scroll = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; Grid.SetRow(scroll, 1); root.Children.Add(scroll);
        body.Children.Add(_heading); body.Children.Add(_instruction);
        var sample = new StackPanel(); var bitmap = new BitmapImage(); bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad; bitmap.UriSource = new Uri(source); bitmap.EndInit(); bitmap.Freeze();
        sample.Children.Add(new Image { Source = bitmap, Height = 70, Margin = new Thickness(0, 0, 0, 8) });
        sample.Children.Add(WorkflowForms.Text("Practice photo.png", 14)); sample.Children.Add(WorkflowForms.Text("DRAG THIS PHOTO", 11, true));
        _tile = WorkflowForms.Card(sample, true); _tile.Cursor = Cursors.Hand; _tile.ToolTip = "Drag this sample file, just as you would drag a photo from Explorer.";
        _tile.PreviewMouseLeftButtonDown += (_, e) => _dragStart = e.GetPosition(_tile);
        _tile.MouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(_tile) - _dragStart).Length < 5 || IsDragging) return;
            IsDragging = true;
            try { DragDrop.DoDragDrop(_tile, CreateDragData(), DragDropEffects.Copy); }
            finally { IsDragging = false; }
        };
        body.Children.Add(_tile);
        _instruction.Text = shortcut == "Disabled" ? "Drag the photo onto WebP. Use Open wheel if needed." : $"Drag this photo, tap {shortcut}, then drop it onto WebP.";
        _openWheel = WorkflowForms.Button("Open wheel instead", () => ShowWheelRequested?.Invoke()); body.Children.Add(_openWheel);
        _watch = WorkflowForms.Button("Show me how", () => WatchRequested?.Invoke(), true); body.Children.Add(_watch);
        _result = WorkflowForms.Button("Open converted photo", () => { try { if (_output != null && File.Exists(_output)) Process.Start(new ProcessStartInfo(_output) { UseShellExecute = true }); } catch (Exception ex) { _status.Text = "Windows could not open the image: " + ex.Message; } }, true); _result.Visibility = Visibility.Collapsed; body.Children.Add(_result);
        _repeat = WorkflowForms.Button("Try dragging it myself", () => Reset(shortcut)); _repeat.Visibility = Visibility.Collapsed; body.Children.Add(_repeat);
        _own = WorkflowForms.Button("Use my own files", () => UseOwnFilesRequested?.Invoke()); _own.Visibility = Visibility.Collapsed; body.Children.Add(_own);
        _actions = WorkflowForms.Button("Explore saved actions", () => ActionsRequested?.Invoke()); _actions.Visibility = Visibility.Collapsed; body.Children.Add(_actions);
        var footer = new StackPanel(); Grid.SetRow(footer, 2); root.Children.Add(footer); footer.Children.Add(_status); footer.Children.Add(WorkflowForms.Button("Finish tour", Close));
        _status.Text = "Only the generated sample photo is used. Your own files are not touched.";
    }
    internal DataObject CreateDragData() => new(DataFormats.FileDrop, new[] { _source });
    public void Reset(string shortcut)
    {
        _heading.Text = "1. Try it yourself"; _instruction.Text = shortcut == "Disabled" ? "Use Open wheel, then drop the sample photo on WebP." : $"Drag the sample photo, tap {shortcut}, and drop onto WebP. You can also open the wheel below and click WebP.";
        _watch.IsEnabled = _openWheel.IsEnabled = true; _watch.Visibility = _openWheel.Visibility = _tile.Visibility = Visibility.Visible;
        _result.Visibility = _repeat.Visibility = _own.Visibility = _actions.Visibility = Visibility.Collapsed; _tile.IsEnabled = true;
    }
    public void WheelReady()
    { _heading.Text = "2. Choose WebP on the real wheel"; _instruction.Text = "Move over WebP, then let go of the mouse. The highlighted action is the one that will run. You can click WebP too."; }
    public void Showing(string heading, string instruction)
    { _heading.Text = heading; _instruction.Text = instruction; _watch.IsEnabled = _openWheel.IsEnabled = _tile.IsEnabled = false; }
    public void Completed(string output)
    {
        _output = output; _heading.Text = "3. Your converted photo is ready";
        _instruction.Text = "That was a real PNG → WebP conversion. The original PNG is still there. In everyday use, copies are saved beside the originals by default.";
        _status.Text = $"Finished copy: {Path.GetFileName(output)} · {new FileInfo(output).Length / 1024d:0.#} KB";
        _result.Visibility = _repeat.Visibility = _own.Visibility = _actions.Visibility = Visibility.Visible;
        _tile.Visibility = _watch.Visibility = _openWheel.Visibility = Visibility.Collapsed;
    }
    public void Failed(string message)
    { _heading.Text = "Let's try that again"; _instruction.Text = message; _watch.IsEnabled = _openWheel.IsEnabled = _tile.IsEnabled = true; _watch.Visibility = _openWheel.Visibility = _tile.Visibility = Visibility.Visible; }
}
