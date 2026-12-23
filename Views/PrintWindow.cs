using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Drawing;
using Fliquora.Core.Services;
using Fliquora.Desktop.Printing;
using Fliquora.Desktop.UI;
using Microsoft.Win32;
using System.Windows.Threading;
using Brushes = System.Windows.Media.Brushes;

namespace Fliquora.Desktop.Views;

public sealed class PrintWindow : Window
{
    private readonly string[] _files;
    private readonly PrintProfileStore _store;
    private PrintInput? _input;
    private readonly ComboBox _printer = new(), _paper = new(), _orientation = WorkflowForms.Choices(new[] { "Portrait", "Landscape" }),
        _color = WorkflowForms.Choices(new[] { "Color", "Black and white" }), _duplex = new(), _layout = WorkflowForms.Choices(new[] { "1 page per side", "2 pages per side", "4 pages per side" }),
        _subset = WorkflowForms.Choices(new[] { "All pages", "Odd pages", "Even pages" }), _quality = WorkflowForms.Choices(new[] { "Standard · 200 DPI", "Fine · 300 DPI" }), _presets = new();
    private readonly TextBox _copies = new() { Text = "1" }, _range = new(), _presetName = new();
    private readonly CheckBox _reverse = new() { Content = "Reverse page order" }, _actual = new() { Content = "Keep original size where it fits" };
    private readonly TextBlock _message = WorkflowForms.Text("Loading your files and printers…", 12), _summary = WorkflowForms.Text("", 13), _previewLabel = WorkflowForms.Text("", 12);
    private readonly System.Windows.Controls.Image _preview = new() { Stretch = Stretch.Uniform, MaxHeight = 480 };
    private readonly Button _print = WorkflowForms.Button("Print", () => { }, true), _cancel = WorkflowForms.Button("Close", () => { }), _previous = WorkflowForms.Button("Previous", () => { }), _next = WorkflowForms.Button("Next", () => { });
    private readonly StackPanel _settings = new();
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _printing;
    private PrinterChoice[] _printers = Array.Empty<PrinterChoice>();
    private Task _previewTask = Task.CompletedTask;
    private readonly List<Task> _previews = new();
    private readonly DispatcherTimer _previewTimer = new() { Interval = TimeSpan.FromMilliseconds(160) };
    private bool _loading = true, _busy, _closed;
    private int _side, _previewVersion;
    private readonly string _mode;
    public string? ResultMessage { get; private set; }
    public PrintWindow(IEnumerable<string> files, string mode = "print", string? stateDirectory = null)
    {
        _files = files.ToArray(); _mode = mode; _store = new(stateDirectory);
        Title = "Fliquora — Print"; Width = 990; Height = 760; MinWidth = 780; MinHeight = 540; MaxWidth = 1150; MaxHeight = 920;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; WindowFinish.Attach(this); SourceInitialized += (_, _) => ScreenPlacement.FitAndCenter(this);
        var root = new Grid { Margin = new Thickness(24) }; Content = root;
        root.RowDefinitions.Add(new() { Height = GridLength.Auto }); root.RowDefinitions.Add(new()); root.RowDefinitions.Add(new() { Height = GridLength.Auto });
        var heading = new StackPanel(); heading.Children.Add(WorkflowForms.Text("Ready for the printer.", 25)); heading.Children.Add(WorkflowForms.Text("Choose a printer. Check the page. Print.", 13, true)); root.Children.Add(heading);
        var content = new Grid(); content.ColumnDefinitions.Add(new() { Width = new GridLength(345) }); content.ColumnDefinitions.Add(new()); Grid.SetRow(content, 1); root.Children.Add(content);
        var scroll = new ScrollViewer { Content = _settings, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(0, 0, 14, 0) }; content.Children.Add(scroll);
        var printerRow = new DockPanel(); var refresh = WorkflowForms.Button("Refresh", async () => await RefreshPrinters()); DockPanel.SetDock(refresh, Dock.Right); printerRow.Children.Add(refresh); printerRow.Children.Add(_printer); WorkflowForms.Label(_settings, "Printer", printerRow);
        _settings.Children.Add(WorkflowForms.Text("Includes Windows virtual and network printers. A listed printer may be offline; check its status in Windows.", 11, true));
        var quick = new WrapPanel(); quick.Children.Add(WorkflowForms.Button("Everyday", () => Quick(false, 0))); quick.Children.Add(WorkflowForms.Button("Office draft", () => Quick(true, 0))); quick.Children.Add(WorkflowForms.Button("Handout", () => Quick(true, 1))); _settings.Children.Add(quick);
        var basic = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 }; _settings.Children.Add(basic);
        void Field(Panel parent, string label, FrameworkElement input) { var panel = new StackPanel { Margin = new Thickness(0, 0, 10, 0) }; WorkflowForms.Label(panel, label, input); parent.Children.Add(panel); }
        Field(basic, "Copies · 1–99", _copies); Field(basic, "Pages · blank means all", _range);
        _range.ToolTip = "Page numbers across all selected files, in selection order. For example: 1-3, 5";
        Field(basic, "Paper", _paper); Field(basic, "Orientation", _orientation); Field(basic, "Color", _color); Field(basic, "Sides", _duplex);
        WorkflowForms.Label(_settings, "Pages on each side", _layout);
        var extra = new StackPanel(); WorkflowForms.Label(extra, "Page filter", _subset); extra.Children.Add(_reverse); extra.Children.Add(_actual); WorkflowForms.Label(extra, "Render quality", _quality);
        extra.Children.Add(WorkflowForms.Text("Fit to printable area preserves the whole page. Original size shrinks oversized pages to prevent clipping. Photos use their first frame; PDF pages are rasterized for printing.", 11, true));
        var native = WorkflowForms.Button("Open Windows printer settings", () => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:printers") { UseShellExecute = true }); } catch (Exception ex) { _message.Text = ex.Message; } }); extra.Children.Add(native);
        _settings.Children.Add(new Expander { Header = "More print options", Content = extra, Margin = new Thickness(0, 0, 0, 16) });
        var presetBody = new StackPanel(); WorkflowForms.Label(presetBody, "Saved setup", _presets); presetBody.Children.Add(WorkflowForms.Button("Use preset", UsePreset)); WorkflowForms.Label(presetBody, "Name this setup", _presetName); presetBody.Children.Add(WorkflowForms.Button("Save preset", SavePreset));
        presetBody.Children.Add(WorkflowForms.Text("Presets remember the printer and layout. Copies reset to 1 and page ranges reset to all, so another document is not printed with stale limits.", 11, true));
        _settings.Children.Add(new Expander { Header = "My print presets", Content = presetBody, Margin = new Thickness(0, 0, 0, 16) });
        var fileList = new ListBox { MaxHeight = 130, ItemsSource = _files.Select((path, i) => $"{i + 1}. {Path.GetFileName(path)}").ToArray() };
        _settings.Children.Add(new Expander { Header = "Files · selection order", Content = fileList });
        var previewPanel = new Grid { Margin = new Thickness(14, 0, 0, 0) }; Grid.SetColumn(previewPanel, 1); content.Children.Add(previewPanel);
        previewPanel.RowDefinitions.Add(new() { Height = GridLength.Auto }); previewPanel.RowDefinitions.Add(new()); previewPanel.RowDefinitions.Add(new() { Height = GridLength.Auto });
        previewPanel.Children.Add(_summary);
        var previewFrame = new Border { Background = Brushes.White, BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(1), Padding = new Thickness(6), Child = _preview }; Grid.SetRow(previewFrame, 1); previewPanel.Children.Add(previewFrame);
        var paging = new DockPanel { Margin = new Thickness(0, 12, 0, 0) }; Grid.SetRow(paging, 2); previewPanel.Children.Add(paging); paging.Children.Add(_previous); paging.Children.Add(_next); paging.Children.Add(_previewLabel);
        var footer = new DockPanel { Margin = new Thickness(0, 16, 0, 0) }; Grid.SetRow(footer, 2); root.Children.Add(footer);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(buttons, Dock.Right); footer.Children.Add(buttons); buttons.Children.Add(_cancel); buttons.Children.Add(_print); footer.Children.Add(_message);
        _print.IsEnabled = false; _print.Click += async (_, _) => await Print(); _cancel.Click += (_, _) => { if (_busy) _printing?.Cancel(); else Close(); };
        _previewTimer.Tick += (_, _) => { _previewTimer.Stop(); _previews.RemoveAll(task => task.IsCompleted); _previewTask = Preview(_previewVersion); _previews.Add(_previewTask); };
        _previous.Click += (_, _) => { _side = Math.Max(0, _side - 1); RequestPreview(false); }; _next.Click += (_, _) => { _side++; RequestPreview(false); };
        _printer.SelectionChanged += (_, _) => { if (!_loading) { PrinterChanged(); RequestPreview(); } };
        foreach (var combo in new[] { _paper, _orientation, _color, _duplex, _layout, _subset, _quality }) combo.SelectionChanged += (_, _) => { if (!_loading) RequestPreview(); };
        foreach (var text in new[] { _copies, _range }) text.TextChanged += (_, _) => { if (!_loading) RequestPreview(); };
        foreach (var check in new[] { _reverse, _actual }) { check.Checked += (_, _) => { if (!_loading) RequestPreview(); }; check.Unchecked += (_, _) => { if (!_loading) RequestPreview(); }; }
        Loaded += async (_, _) => await LoadInput();
        Closing += (_, e) => { if (_busy) { e.Cancel = true; _message.Text = "Wait for spooling to finish, or use Cancel sending. Pages already sent may still print."; } };
        Closed += (_, _) => { _closed = true; _previewTimer.Stop(); _lifetime.Cancel(); _ = DisposeWhenReady(); };
    }
    private async Task DisposeWhenReady() { try { await Task.WhenAll(_previews); } catch { } _input?.Dispose(); _lifetime.Dispose(); }
    private async Task LoadInput()
    {
        try
        {
            var input = await Task.Run(() => PrintInput.Open(_files, _lifetime.Token));
            if (_closed) { input.Dispose(); return; } _input = input;
            await RefreshPrinters(); if (_closed) return;
            Apply(_store.Last);
            if (_mode == "printBW") _color.SelectedIndex = 1;
            if (_mode is "printTwo" or "printFour") _layout.SelectedIndex = _mode == "printTwo" ? 1 : 2;
            _presets.ItemsSource = _store.Presets.Keys.ToArray(); _loading = false; RequestPreview();
        }
        catch (Exception ex) { if (!_closed) _message.Text = ex.Message; }
    }
    private async Task RefreshPrinters()
    {
        string preferred = (_printer.SelectedItem as PrinterChoice)?.Name ?? _store.Last.Printer;
        bool old = _loading; _loading = true;
        try
        {
            _printers = await Task.Run(PrintService.Printers); if (_closed) return;
            _printer.ItemsSource = _printers; _printer.SelectedItem = _printers.FirstOrDefault(p => p.Name == preferred) ?? _printers.FirstOrDefault(); PrinterChanged();
            _message.Text = _printers.Length == 0 ? "No printers found. Add a printer in Windows settings, then Refresh." : $"{_printers.Length} printers found. Choose the one you want.";
        }
        catch (Exception ex) { _message.Text = "Printers could not be loaded: " + ex.Message; }
        finally { _loading = old; if (!old) RequestPreview(); }
    }
    private void PrinterChanged()
    {
        bool old = _loading; _loading = true;
        if (_printer.SelectedItem is PrinterChoice printer)
        {
            string? oldPaper = _paper.SelectedItem as string;
            _paper.ItemsSource = printer.Papers.Select(p => p.PaperName).ToArray();
            _paper.SelectedItem = printer.Papers.FirstOrDefault(p => p.PaperName == oldPaper)?.PaperName ?? printer.Papers.FirstOrDefault(p => p.Kind == System.Drawing.Printing.PaperKind.A4)?.PaperName ?? printer.Papers.FirstOrDefault()?.PaperName;
            _duplex.ItemsSource = printer.Duplex ? new[] { "One-sided", "Two-sided · long edge", "Two-sided · short edge" } : new[] { "One-sided" }; _duplex.SelectedIndex = 0;
            _color.IsEnabled = printer.Color; if (!printer.Color) _color.SelectedIndex = 1;
        }
        _loading = old;
    }
    private void Apply(PrintOptions options)
    {
        bool old = _loading; _loading = true;
        var printer = _printers.FirstOrDefault(p => p.Name == options.Printer);
        if (printer != null) { _printer.SelectedItem = printer; PrinterChanged(); }
        if (_paper.Items.Contains(options.Paper)) _paper.SelectedItem = options.Paper;
        _orientation.SelectedIndex = options.Landscape ? 1 : 0; _color.SelectedIndex = options.Grayscale || _printer.SelectedItem is PrinterChoice { Color: false } ? 1 : 0;
        if (_duplex.Items.Contains(options.Sides)) _duplex.SelectedItem = options.Sides;
        _layout.SelectedIndex = options.PerSide == 4 ? 2 : options.PerSide == 2 ? 1 : 0;
        _actual.IsChecked = options.ActualSize; _quality.SelectedIndex = options.Dpi == 300 ? 1 : 0; _loading = old;
    }
    private void Quick(bool gray, int layout) { _loading = true; _color.SelectedIndex = gray || !_color.IsEnabled ? 1 : 0; _layout.SelectedIndex = layout; _loading = false; RequestPreview(); }
    private PrintOptions Options()
    {
        if (_printer.SelectedItem is not PrinterChoice printer) throw new ArgumentException("Choose an available printer.");
        if (_paper.SelectedItem is not string paper) throw new ArgumentException("Choose a supported paper size.");
        if (!int.TryParse(_copies.Text, out int copies) || copies is < 1 or > 99) throw new ArgumentException("Choose 1–99 copies.");
        return new() { Printer = printer.Name, Paper = paper, Copies = copies, Landscape = _orientation.SelectedIndex == 1,
            Grayscale = _color.SelectedIndex == 1, Sides = _duplex.SelectedItem?.ToString() ?? "One-sided", PerSide = _layout.SelectedIndex == 2 ? 4 : _layout.SelectedIndex == 1 ? 2 : 1,
            Range = _range.Text, Subset = _subset.SelectedItem?.ToString() ?? "All pages", Reverse = _reverse.IsChecked == true, ActualSize = _actual.IsChecked == true, Dpi = _quality.SelectedIndex == 1 ? 300 : 200 };
    }
    private void RequestPreview(bool reset = true)
    {
        if (_input == null || _busy || _closed) return;
        if (reset) _side = 0;
        ++_previewVersion; _print.IsEnabled = false; _previewTimer.Stop(); _previewTimer.Start();
    }
    private async Task Preview(int version)
    {
        try
        {
            var options = Options(); var pages = PrintPlan.Pages(options.Range, _input!.Pages.Count, options.Subset, options.Reverse); var sides = PrintPlan.Sides(pages, options.PerSide);
            _side = Math.Clamp(_side, 0, sides.Length - 1); int side = _side;
            var paper = ((PrinterChoice)_printer.SelectedItem).Papers.First(p => p.PaperName == options.Paper);
            int width = options.Landscape ? paper.Height : paper.Width, height = options.Landscape ? paper.Width : paper.Height;
            if (width <= 40 || height <= 40 || width > 10000 || height > 10000) throw new ArgumentException("Choose a supported paper size.");
            static string Count(int count, string unit) => count + " " + unit + (count == 1 ? "" : "s");
            _summary.Text = $"{Count(_input.FileCount, "file")} · {Count(pages.Length, "page")} selected\n{Count(sides.Length, "side")} × {options.Copies} {(options.Copies == 1 ? "copy" : "copies")} · {options.Printer}";
            _previewLabel.Text = $"Side {side + 1} of {sides.Length}"; _previous.IsEnabled = side > 0; _next.IsEnabled = side < sides.Length - 1;
            var previewOptions = options.Copy(); previewOptions.Dpi = 60;
            // Preview uses the same page fitting/N-up renderer, at lower resolution.
            var bytes = await Task.Run(() =>
            {
                _lifetime.Token.ThrowIfCancellationRequested();
                double scale = Math.Min(1, 850d / Math.Max(width, height));
                using var bitmap = new Bitmap(Math.Max(1, (int)(width * scale)), Math.Max(1, (int)(height * scale)));
                using var graphics = Graphics.FromImage(bitmap); graphics.Clear(System.Drawing.Color.White); graphics.ScaleTransform((float)scale, (float)scale);
                lock (_input) PrintService.DrawSide(graphics, _input, sides[side], new RectangleF(20, 20, width - 40, height - 40), previewOptions, _lifetime.Token);
                using var memory = new MemoryStream(); bitmap.Save(memory, System.Drawing.Imaging.ImageFormat.Png); return memory.ToArray();
            });
            if (_closed || version != _previewVersion) return;
            using var stream = new MemoryStream(bytes); var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.StreamSource = stream; image.EndInit(); image.Freeze(); _preview.Source = image;
            _message.Text = "Preview is approximate; printer margins may differ. Nothing is sent until you click Print."; _print.IsEnabled = true;
        }
        catch (Exception ex) { if (!_closed && version == _previewVersion) { _message.Text = ex.Message; _preview.Source = null; _print.IsEnabled = false; } }
    }
    private void UsePreset()
    { if (_presets.SelectedItem is string name && _store.Presets.TryGetValue(name, out var options)) { if (!_printers.Any(p => p.Name == options.Printer)) { _message.Text = "The preset's printer is not available. Refresh or choose another printer."; return; } Apply(options); RequestPreview(); } }
    private void SavePreset()
    { try { _store.Remember(Options(), _presetName.Text); _presets.ItemsSource = _store.Presets.Keys.ToArray(); _message.Text = "Print preset saved on this PC."; } catch (Exception ex) { _message.Text = ex.Message; } }
    private async Task Print()
    {
        if (_busy || _input == null || !_print.IsEnabled) return;
        bool started = false;
        try
        {
            var options = Options(); string? pdfOutput = null;
            if (options.Printer == "Microsoft Print to PDF")
            {
                var picker = new SaveFileDialog { Title = "Save the printed PDF", Filter = "PDF (*.pdf)|*.pdf", FileName = "Printed document.pdf", OverwritePrompt = true };
                if (picker.ShowDialog(this) != true) return;
                if (File.Exists(picker.FileName)) throw new IOException("Choose a new filename. Existing files are preserved."); pdfOutput = picker.FileName;
            }
            started = true; _busy = true; _settings.IsEnabled = false; _print.IsEnabled = false; _previous.IsEnabled = _next.IsEnabled = false; _cancel.Content = "Cancel sending";
            _printing = new CancellationTokenSource(); await Task.WhenAll(_previews);
            await PrintService.SendAsync(_input, options, new Progress<string>(message => _message.Text = message), _printing.Token, pdfOutput);
            ResultMessage = pdfOutput != null ? "Sent to Microsoft Print to PDF. Saved destination: " + pdfOutput : "Sent to " + options.Printer + ". Check the Windows queue and printer for completion.";
            try { _store.Remember(options); } catch { ResultMessage += " Print preferences could not be saved."; }
            _message.Text = ResultMessage; _cancel.Content = "Done";
        }
        catch (OperationCanceledException) { _message.Text = "Sending cancelled. Pages already sent may still print; check the Windows print queue before trying again."; }
        catch (Exception ex) { _message.Text = ex.Message + " Check the print queue before retrying; some pages may have been sent."; }
        finally { _busy = false; _printing?.Dispose(); _printing = null; if (started) _cancel.Content = "Done"; }
    }
}
