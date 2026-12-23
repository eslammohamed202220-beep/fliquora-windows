using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Fliquora.Core.Services;
using Fliquora.Desktop.Printing;
using Fliquora.Desktop.UI;
using Microsoft.Win32;

namespace Fliquora.Desktop.Views;

public sealed partial class PrintDeskWindow : Window
{
    private readonly PrintBatch _batch = new();
    private readonly HashSet<string> _selected = new();
    private readonly PrintProfileStore _profiles;
    private readonly string[] _initial;
    private readonly string _mode;
    private readonly CancellationTokenSource _life = new();
    private readonly List<Task> _tasks = new();
    private readonly ListBox _files = new();
    private readonly WrapPanel _groups = new();
    private readonly ComboBox _printer = new(), _paper = new(), _color = WorkflowForms.Choices(new[] { "Color", "Black and white" }),
        _sides = new(), _orientation = WorkflowForms.Choices(new[] { "Portrait", "Landscape" }),
        _layout = WorkflowForms.Choices(new[] { "Normal · 1 per side", "2 per side", "4 per side", "Booklet" }),
        _subset = WorkflowForms.Choices(new[] { "All pages", "Odd pages", "Even pages" }), _presets = new();
    private readonly ComboBox _binding = WorkflowForms.Choices(new[] { "Left binding", "Right binding · Arabic" });
    private readonly ComboBox _quality = WorkflowForms.Choices(new[] { "Standard · 200 DPI", "High · 300 DPI" });
    private readonly CheckBox _actualSize = new() { Content = "Keep original size · shrink oversized pages" };
    private readonly TextBox _copies = new() { Text = "1" }, _range = new(), _presetName = new();
    private readonly CheckBox _numbers = new() { Content = "Label each page with filename and page number" }, _reverse = new() { Content = "Reverse selected page order" };
    private readonly TextBlock _status = WorkflowForms.Text("Add files, select a group, choose its settings.", 12), _count = WorkflowForms.Text("", 12, true),
        _selectionInfo = WorkflowForms.Text("", 13), _previewLabel = WorkflowForms.Text("Select a prepared file to preview.", 12, true), _guidance = WorkflowForms.Text("", 12, true);
    private readonly System.Windows.Controls.Image _preview = new() { Stretch = Stretch.Uniform, MaxHeight = 230 };
    private readonly StackPanel _editor = new();
    private readonly Button _send = WorkflowForms.Button("Print all files", () => { }, true), _close = WorkflowForms.Button("Close", () => { }),
        _previous = WorkflowForms.Button("‹", () => { }), _next = WorkflowForms.Button("›", () => { });
    private readonly DispatcherTimer _previewTimer = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private PrinterChoice[] _printers = Array.Empty<PrinterChoice>();
    private PrintOptions _draft = new();
    private Task _preparing = Task.CompletedTask;
    private CancellationTokenSource? _sending;
    private bool _loading = true, _closed, _busy, _draftDirty, _rendering, _syncSelection;
    private readonly Dictionary<string, CheckBox> _checks = new();
    private int _previewVersion, _previewSide;
    private readonly StackPanel _commands = new() { Orientation = Orientation.Horizontal };
    private static readonly Brush[] GroupBrushes = new[] { "#2873AF", "#168578", "#7754AC", "#AD7425", "#AB466D" }.Select(code => (Brush)new SolidColorBrush((Color)ColorConverter.ConvertFromString(code))).ToArray();
    public string? ResultMessage { get; private set; }
    private async Task RefreshPrinters()
    {
        if (_busy) return; string preferred = (_printer.SelectedItem as PrinterChoice)?.Name ?? _profiles.Last.Printer;
        bool old = _loading; _loading = true;
        try { var printers = await Task.Run(PrintService.Printers); if (_closed) return; _printers = printers; _printer.ItemsSource = printers; _printer.SelectedItem = printers.FirstOrDefault(p => p.Name == preferred) ?? printers.FirstOrDefault(); DeviceChanged(); }
        catch (Exception ex) { _status.Text = ex.Message; }
        finally { _loading = old; RefreshSummary(); }
    }
    private void DeviceChanged()
    {
        bool old = _loading; _loading = true;
        if (_printer.SelectedItem is PrinterChoice device)
        {
            string? paper = _paper.SelectedItem as string; _paper.ItemsSource = device.Papers.Select(p => p.PaperName).ToArray(); _paper.SelectedItem = device.Papers.FirstOrDefault(p => p.PaperName == paper)?.PaperName ?? device.Papers.FirstOrDefault(p => p.Kind == System.Drawing.Printing.PaperKind.A4)?.PaperName ?? device.Papers.FirstOrDefault()?.PaperName;
            string? sides = _sides.SelectedItem as string; _sides.ItemsSource = device.Duplex ? new[] { "One-sided", "Two-sided · long edge", "Two-sided · short edge" } : new[] { "One-sided" }; _sides.SelectedItem = _sides.Items.Contains(sides) ? sides : "One-sided";
            _color.IsEnabled = device.Color; if (!device.Color) _color.SelectedIndex = 1;
            _status.Text = device.Name + (device.Duplex ? " · automatic duplex available" : " · no automatic duplex reported") + ". Review groups before printing.";
        }
        else _status.Text = "No printers found. Add a printer in Windows settings, then Refresh printers.";
        _loading = old; if(!old)SettingsChanged(); RefreshSummary(); PreviewSoon();
    }
    private PrintOptions ReadControls()
    {
        if (!int.TryParse(_copies.Text, out int copies) || copies is < 1 or > 99) throw new ArgumentException("Choose 1–99 copies.");
        bool booklet = _layout.SelectedIndex == 3;
        return new() { Printer = (_printer.SelectedItem as PrinterChoice)?.Name ?? "", Paper = _paper.SelectedItem as string ?? "", Copies = copies,
            Grayscale = _color.SelectedIndex == 1, Sides = _sides.SelectedItem as string ?? "One-sided", Landscape = booklet || _orientation.SelectedIndex == 1,
            PerSide = booklet || _layout.SelectedIndex == 1 ? 2 : _layout.SelectedIndex == 2 ? 4 : 1, Booklet = booklet, NumberPages = _numbers.IsChecked == true,
            Range = _range.Text.Trim(), Subset = _subset.SelectedItem as string ?? "All pages", Reverse = _reverse.IsChecked == true, RightBinding = _binding.SelectedIndex == 1, Dpi = _quality.SelectedIndex == 1 ? 300 : 200, ActualSize = _actualSize.IsChecked == true };
    }
    private void SetControls(PrintOptions options, bool restoreDevice = false)
    {
        bool old = _loading; _loading = true; _draft = options.Copy();
        if (restoreDevice)
        {
            if (_printers.FirstOrDefault(p => p.Name == options.Printer) is { } printer) { _printer.SelectedItem = printer; DeviceChanged(); }
            if (_paper.Items.Contains(options.Paper)) _paper.SelectedItem = options.Paper;
        }
        _layout.SelectedIndex = options.Booklet ? 3 : options.PerSide == 4 ? 2 : options.PerSide == 2 ? 1 : 0;
        _copies.Text = options.Copies.ToString(); _color.SelectedIndex = options.Grayscale || _printer.SelectedItem is PrinterChoice { Color: false } ? 1 : 0; _orientation.SelectedIndex = options.Landscape ? 1 : 0;
        _sides.SelectedItem = _sides.Items.Contains(options.Sides) ? options.Sides : "One-sided"; _range.Text = options.Range; _numbers.IsChecked = options.NumberPages; _subset.SelectedItem = options.Subset; _reverse.IsChecked = options.Reverse;
        _binding.SelectedIndex = options.RightBinding ? 1 : 0; _quality.SelectedIndex = options.Dpi == 300 ? 1 : 0; _actualSize.IsChecked = options.ActualSize; _loading = old; _draftDirty = false; UpdateGuidance(); RefreshSummary();
    }
    private void Quick(int index) { bool wasBooklet=_layout.SelectedIndex==3;_loading=true;_layout.SelectedIndex=index;if(index==3){_orientation.SelectedIndex=1;if(_sides.Items.Contains("Two-sided · short edge"))_sides.SelectedItem="Two-sided · short edge";}else if(wasBooklet){_orientation.SelectedIndex=0;if(_sides.SelectedItem as string!="One-sided"&&_sides.Items.Contains("Two-sided · long edge"))_sides.SelectedItem="Two-sided · long edge";}_loading=false;SettingsChanged(); }
    private void SettingsChanged() { if (_loading||_busy) return; _draftDirty = true; UpdateGuidance(); ApplySelected(); RefreshSummary(); PreviewSoon(); }
    private void UpdateGuidance() { foreach(var pair in _layoutButtons){bool active=pair.Key==_layout.SelectedIndex;pair.Value.SetResourceReference(Control.BackgroundProperty,active?"AccentSoftBrush":"PanelBrush");pair.Value.SetResourceReference(Control.BorderBrushProperty,active?"AccentBrush":"BorderBrush");pair.Value.FontWeight=active?FontWeights.SemiBold:FontWeights.Normal;} _guidance.Visibility=_layout.SelectedIndex==3?Visibility.Visible:Visibility.Collapsed;_guidance.Text=_printer.SelectedItem is PrinterChoice {Duplex:true}?"Booklet uses landscape and short-edge duplex. Fold the sheets in half; binding direction is in More settings.":"This printer reports one-sided only. Booklet pages are arranged for folding; choose a duplex printer for finished booklets."; }
    private async Task AddFiles(IEnumerable<string> paths)
    {
        if (_busy || _closed) return;
        var additions = paths.Where(path => !_batch.Items.Any(i => i.Path.Equals(path, StringComparison.OrdinalIgnoreCase))).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (_batch.Items.Count + additions.Length > 200) { _status.Text = "Use up to 200 files per queue."; return; }
        var previous = _preparing;
        async Task Prepare()
        {
            await previous; if (_closed) return;
            PrintOptions defaults; try { defaults = ReadControls(); } catch { defaults = new(); }
            PrintBatchItem[] added; try { added = _batch.Add(additions, defaults); } catch (ArgumentException ex) { _status.Text = ex.Message; return; }
            RenderRows();
            foreach (var item in added)
            {
                if (_closed) break;
                try { await _batch.PrepareAsync(item, _life.Token); } catch (OperationCanceledException) { break; }
                if (!_closed) { RenderRows(); _status.Text = item.Error ?? $"{item.Name} is ready."; }
            }
            if (!_closed) SelectItems(_batch.Items.Where(i => !i.Sent && !i.NeedsReview));
        }
        _send.IsEnabled = false; _preparing = Prepare(); await _preparing; if (!_closed) RefreshSummary();
    }
    private void SelectItems(IEnumerable<PrintBatchItem> items)
    {
        var chosen=items.ToArray();_selected.Clear(); foreach (var item in chosen) _selected.Add(item.Id); _previewFile=chosen.FirstOrDefault()?.Id; RenderRows(); SelectionChanged();
    }
    private void SelectionChanged()
    {
        var chosen = _batch.Items.Where(i => _selected.Contains(i.Id)).ToArray();
        _selectionInfo.Text = _individual.IsChecked!=true?"Settings for all files":chosen.Length==0?"Select files to customize":$"Settings for {chosen.Length} selected file{(chosen.Length==1?"":"s")}";
        if(chosen.Length>0) {SetControls(chosen[0].Options);_error.Text=chosen.Select(i=>i.GroupId).Distinct().Count()>1?"Selected files use different settings. Changes apply to all selected files.":"";}
        RefreshSummary();
        PreviewSoon();
    }
    private void RenderRows()
    {
        _rendering = true; _files.Items.Clear(); _groups.Children.Clear(); _checks.Clear();
        _previewFile ??= _batch.Items.FirstOrDefault()?.Id;
        foreach (var group in _batch.Items.GroupBy(i => i.GroupId))
        { var first = group.First(); var button = WorkflowForms.Button(first.GroupName + " · " + group.Count(), () => SelectItems(group.ToArray())); button.BorderBrush = GroupBrushes[first.GroupColor]; button.BorderThickness = new Thickness(2); _groups.Children.Add(button); }
        if (_batch.Items.Count == 0) { _files.Items.Add(WorkflowForms.Text("Drop your files here\nPDF · photos · Word · PowerPoint · Excel\nOffice files need the corresponding registered Microsoft Office app.", 14, true)); }
        foreach (var item in _batch.Items)
        {
            var row = new Grid { Margin = new Thickness(0, 2, 0, 2) }; row.ColumnDefinitions.Add(new() { Width = new GridLength(_individual.IsChecked==true?24:0) }); row.ColumnDefinitions.Add(new());
            var check = new CheckBox { Style = new Style(typeof(CheckBox)), IsChecked = _selected.Contains(item.Id), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Select " + item.Name }; System.Windows.Automation.AutomationProperties.SetName(check, "Select " + item.Name); row.Children.Add(check);
            check.Visibility=_individual.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
            var details = new StackPanel(); Grid.SetColumn(details, 1); row.Children.Add(details);
            var title = WorkflowForms.Text(item.Name, 13); title.FontWeight = FontWeights.SemiBold; title.Margin = new Thickness(0, 0, 0, 4); title.TextTrimming = TextTrimming.CharacterEllipsis; details.Children.Add(title);
            var badgeRow = new WrapPanel(); var badge = new Border { Background = GroupBrushes[item.GroupColor], CornerRadius = new CornerRadius(4), Padding = new Thickness(7, 2, 7, 2), Margin = new Thickness(0, 0, 7, 3), Child = new TextBlock { Text = item.GroupName, Foreground = Brushes.White, FontSize = 10 } }; badgeRow.Children.Add(badge); var settings = WorkflowForms.Text(item.SettingsLabel, 11, true); settings.Margin = new Thickness(0); badgeRow.Children.Add(settings); details.Children.Add(badgeRow);
            badge.Visibility=_individual.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
            badgeRow.Visibility=_individual.IsChecked==true?Visibility.Visible:Visibility.Collapsed;title.TextWrapping=TextWrapping.NoWrap;title.ToolTip=item.Name;
            var status = WorkflowForms.Text(item.Status, 11, true); status.Margin = new Thickness(0); details.Children.Add(status);
            var border = new Border { Child = row, BorderBrush = GroupBrushes[item.GroupColor], BorderThickness = new Thickness(_individual.IsChecked==true?3:0, 0, 0, 0), Padding = new Thickness(10, 4, 4, 4), ToolTip = item.Error ?? item.Warning ?? item.Name };
            var container = new ListBoxItem { Content = border, Tag = item, Padding = new Thickness(2, 3, 2, 3), IsSelected = _individual.IsChecked==true?_selected.Contains(item.Id):item.Id==_previewFile }; _files.Items.Add(container); _checks[item.Id] = check;
            check.Checked += (_, _) => { if (_rendering || _syncSelection) return; container.IsSelected = true; }; check.Unchecked += (_, _) => { if (_rendering || _syncSelection) return; container.IsSelected = false; };
        }
        _rendering = false; RefreshSummary();
    }
    private void RefreshSummary()
    {
        _count.Text = $"{_batch.Items.Count} file{(_batch.Items.Count == 1 ? "" : "s")} · {_batch.Items.Count(i => i.Input != null)} prepared · {_batch.Items.Count(i => i.Sent)} sent";
        _send.IsEnabled = !_busy && !_draftDirty && _preparing.IsCompleted && _printer.SelectedItem != null && _paper.SelectedItem != null && _batch.Items.Any(i => !i.Sent) && _batch.Items.Where(i => !i.Sent).All(i => i.Input != null && i.Error == null && !i.NeedsReview);
    }
    private void ApplySelected()
    {
        if (_busy) return;
        try
        {
            var options = ReadControls(); var items = _batch.Items.Where(i => _selected.Contains(i.Id)).ToArray();
            if(items.Length==0){_draftDirty=false;_error.Text="";RefreshSummary();return;}
            foreach (var item in items.Where(i => i.Input != null)) _ = PrintService.PlanSides(item.Input!, options);
            _batch.Assign(items, options); _draft = options; _draftDirty = false;_error.Text=""; RenderRows(); _status.Text = _individual.IsChecked==true?$"Settings updated for {items.Length} selected file(s).": "Ready when you are. Review the preview, then print."; PreviewSoon();
        }
        catch (Exception ex) { _draftDirty=true;_error.Text=ex.Message;_status.Text="Check the highlighted settings before printing.";RefreshSummary(); }
    }
    private void Move(int delta)
    {
        if (_busy || !_preparing.IsCompleted) return;
        var rowIds=SelectedRowIds();var indexes = Enumerable.Range(0, _batch.Items.Count).Where(i => rowIds.Contains(_batch.Items[i].Id)).ToArray(); if (delta > 0) Array.Reverse(indexes);
        foreach (int index in indexes) { int next = index + delta; if (next >= 0 && next < _batch.Items.Count && !rowIds.Contains(_batch.Items[next].Id)) (_batch.Items[index], _batch.Items[next]) = (_batch.Items[next], _batch.Items[index]); }
        RenderRows();
    }
    private void RemoveSelected()
    { if (_busy || !_preparing.IsCompleted) return;var ids=SelectedRowIds(); _batch.Items.RemoveAll(i => ids.Contains(i.Id));_previewFile=null; SelectItems(_batch.Items.Where(i=>!i.Sent&&!i.NeedsReview)); }
    private HashSet<string> SelectedRowIds()=>_files.Items.OfType<ListBoxItem>().Where(row=>row.IsSelected).Select(row=>((PrintBatchItem)row.Tag).Id).ToHashSet();
    private void ResetSelected()
    {
        if (_busy || MessageBox.Show(this, "Some pages may already have printed. Check the Windows queue first. Allow the selected files to be printed again?", "Allow reprint", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        var ids=SelectedRowIds();foreach (var item in _batch.Items.Where(i => ids.Contains(i.Id))) { item.Sent = false; item.NeedsReview = false; item.Status = item.Error == null ? "Ready · reprint allowed" : "Needs attention"; }
        RenderRows(); SelectionChanged();
    }
    private void UsePreset()
    { if (_presets.SelectedItem is string key && _profiles.Presets.TryGetValue(key, out var preset)) { if (!_printers.Any(p => p.Name == preset.Printer)) { _status.Text = "The preset's printer is unavailable. Choose a printer and re-save the preset."; return; } SetControls(preset, restoreDevice: true); SettingsChanged(); } }
    private void SavePreset()
    { try { _profiles.Remember(ReadControls(), _presetName.Text); _presets.ItemsSource = _profiles.Presets.Keys.ToArray(); _status.Text = "Group preset saved on this PC."; } catch (Exception ex) { _status.Text = ex.Message; } }
    private void PreviewSoon(bool reset = true)
    { if (_closed || _busy || _loading) return; if (reset) _previewSide = 0; _previewVersion++; _preview.Source = null; _previewLabel.Text = "Updating preview…"; _previous.IsEnabled = _next.IsEnabled = false; _previewTimer.Stop(); _previewTimer.Start(); }
    private async Task Preview(int version)
    {
        var item = _batch.Items.FirstOrDefault(i => i.Id==_previewFile && i.Input != null)??_batch.Items.FirstOrDefault(i=>i.Input!=null);
        if (item?.Input == null) { _preview.Source = null; _previewLabel.Text = "Select a prepared file to preview."; return; }
        try
        {
            var options = ReadControls(); var sides = PrintService.PlanSides(item.Input, options); _previewSide = Math.Clamp(_previewSide, 0, sides.Length - 1); int side = _previewSide;
            if (_printer.SelectedItem is not PrinterChoice printer || _paper.SelectedItem is not string paperName) return;
            var paper = printer.Papers.First(p => p.PaperName == paperName); int width = options.Landscape ? paper.Height : paper.Width, height = options.Landscape ? paper.Width : paper.Height;
            if (width <= 40 || height <= 40 || width > 10000 || height > 10000) throw new ArgumentException("Choose a valid paper size.");
            options.Dpi = 60; options.DocumentLabel = item.Name;
            byte[] bytes = await Task.Run(() =>
            {
                _life.Token.ThrowIfCancellationRequested(); double scale = 420d / Math.Max(width, height);
                using var bitmap = new System.Drawing.Bitmap(Math.Max(1, (int)(width * scale)), Math.Max(1, (int)(height * scale)));
                using var graphics = System.Drawing.Graphics.FromImage(bitmap); graphics.Clear(System.Drawing.Color.White); graphics.ScaleTransform((float)scale, (float)scale);
                lock (item.Input) PrintService.DrawSide(graphics, item.Input, sides[side], new(20, 20, width - 40, height - 40), options, _life.Token);
                using var stream = new MemoryStream(); bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png); return stream.ToArray();
            });
            if (_closed || version != _previewVersion) return;
            using var memory = new MemoryStream(bytes); var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.StreamSource = memory; image.EndInit(); image.Freeze(); _preview.Source = image;
            _previewLabel.Text = $"{item.Name}\nSide {side + 1} of {sides.Length}"; _previous.IsEnabled = side > 0; _next.IsEnabled = side < sides.Length - 1;
        }
        catch (Exception ex) { if (!_closed && version == _previewVersion) { _preview.Source = null; _previewLabel.Text = ex is OperationCanceledException ? "Preview cancelled" : ex.Message; } }
    }
    private async Task Send()
    {
        if (_busy || !_send.IsEnabled || _printer.SelectedItem is not PrinterChoice printer || _paper.SelectedItem is not string paper) return;
        string? folder = null;
        if (printer.Name == "Microsoft Print to PDF") { var picker = new OpenFolderDialog { Title = "Choose a folder for separate printed PDFs" }; if (picker.ShowDialog(this) != true) return; folder = picker.FolderName; }
        _busy = true; if(_addFiles!=null)_addFiles.IsEnabled=false; _previewTimer.Stop(); _commands.IsEnabled = _editor.IsEnabled = _files.IsEnabled = _printer.IsEnabled = _paper.IsEnabled = _groups.IsEnabled =_individual.IsEnabled= false; _send.IsEnabled = false; _close.Content = "Cancel sending"; _sending = new();
        try
        {
            await Task.WhenAll(_tasks); await _batch.SendAsync(printer.Name, paper, folder, new Progress<string>(text => { _status.Text = text; }), _sending.Token);
            ResultMessage = $"All {_batch.Items.Count} files sent to {printer.Name}. Check Windows/printer for completion."; _status.Text = ResultMessage;
            try { var last = _batch.Items.Last().Options.Copy(); last.Printer = printer.Name; last.Paper = paper; _profiles.Remember(last); } catch { _status.Text += " Print preferences could not be saved."; }
        }
        catch (Exception ex) { _status.Text = ex is OperationCanceledException ? "Sending cancelled. Check the Windows queue; already sent pages may still print." : ex.Message; }
        finally { _busy = false; if(_addFiles!=null)_addFiles.IsEnabled=true; _sending.Dispose(); _sending = null; _commands.IsEnabled = _editor.IsEnabled = _files.IsEnabled = _printer.IsEnabled = _paper.IsEnabled = _groups.IsEnabled =_individual.IsEnabled= true; _close.Content = "Close"; RenderRows(); SelectionChanged(); }
    }
}
