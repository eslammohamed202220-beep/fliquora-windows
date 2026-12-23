using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Microsoft.Win32;
using Fliquora.Core.Models;
using Fliquora.Core.Services;
using Fliquora.Desktop.UI;

namespace Fliquora.Desktop.Views;

public sealed class AutomationWindow : Window
{
    private readonly AutomationStore _store;
    private readonly WatchFolderService _watch;
    private readonly JobQueueService _queue;
    private readonly ContentControl _content = new();
    private readonly TextBlock _message = WorkflowForms.Text("", 12);
    private readonly List<Button> _tabs = new();
    private readonly Dictionary<string, TextBlock> _folderStatus = new();
    private readonly Dictionary<string, Button> _folderRun = new();
    private int _tab;
    public AutomationWindow(AutomationStore store, WatchFolderService watch, JobQueueService queue)
    {
        _store = store; _watch = watch; _queue = queue;
        Title = "Fliquora — File workflows"; Width = 1020; Height = 760; MinWidth = 790; MinHeight = 540;
        MaxWidth = 1120; MaxHeight = 900; WindowStartupLocation = WindowStartupLocation.CenterOwner; WindowFinish.Attach(this);
        SourceInitialized += (_, _) => ScreenPlacement.FitAndCenter(this);
        var root = new Grid { Margin = new Thickness(24), MaxWidth = 1020 }; Content = root;
        root.ColumnDefinitions.Add(new() { Width = new GridLength(190) }); root.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        foreach (var height in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) root.RowDefinitions.Add(new() { Height = height });
        var header = new StackPanel { Margin = new Thickness(0, 0, 0, 22) }; header.Children.Add(WorkflowForms.Text("Your file workflows", 27));
        header.Children.Add(WorkflowForms.Text("Save the steps. Choose when they run.", muted: true)); Grid.SetColumnSpan(header, 2); root.Children.Add(header);
        var navigation = new StackPanel { Margin = new Thickness(0, 0, 20, 0) };
        var navigationScroll = new ScrollViewer { Content = navigation, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetRow(navigationScroll, 1); root.Children.Add(navigationScroll);
        var tabs = new StackPanel(); navigation.Children.Add(tabs);
        foreach (var label in new[] { "Saved actions", "Automatic folders", "Customize wheel" })
        { int index = _tabs.Count; var button = WorkflowForms.Button(label, () => ShowTab(index)); button.HorizontalAlignment = HorizontalAlignment.Stretch; button.HorizontalContentAlignment = HorizontalAlignment.Left; button.Padding = new Thickness(13, 12, 10, 12); _tabs.Add(button); tabs.Children.Add(button); }
        var explanation = new StackPanel { Margin = new Thickness(2, 20, 4, 0) };
        explanation.Children.Add(WorkflowForms.Text("SAME STEPS. TWO WAYS TO RUN.", 10, true));
        explanation.Children.Add(WorkflowForms.Text("Saved actions", 13)); explanation.Children.Add(WorkflowForms.Text("You choose the files and start it from Tools.", 12, true));
        explanation.Children.Add(WorkflowForms.Text("Automatic folders", 13)); explanation.Children.Add(WorkflowForms.Text("New files in a folder trigger your steps.", 12, true)); navigation.Children.Add(explanation);
        Grid.SetRow(_content, 1); Grid.SetColumn(_content, 1); root.Children.Add(_content);
        var footer = new DockPanel { Margin = new Thickness(0, 16, 0, 0) }; Grid.SetRow(footer, 2); Grid.SetColumnSpan(footer, 2); root.Children.Add(footer);
        var close = WorkflowForms.Button("Done", Close); DockPanel.SetDock(close, Dock.Right); footer.Children.Add(close); footer.Children.Add(_message);
        _watch.StatusChanged += WatchChanged; Closed += (_, _) => _watch.StatusChanged -= WatchChanged;
        ShowTab(0); _message.Text = _store.LoadError ?? "Everything runs on this PC. Your originals are kept.";
    }
    private void WatchChanged() => Dispatcher.BeginInvoke(new Action(RefreshStatus));
    private void RefreshStatus()
    {
        foreach (var rule in _store.Settings.WatchFolders)
        {
            if (!_folderStatus.TryGetValue(rule.Id, out var block)) continue;
            var status = _watch.Status.FirstOrDefault(s => s.RuleId == rule.Id);
            if (_folderRun.TryGetValue(rule.Id, out var run)) run.IsEnabled = rule.Enabled && status is { Pending: > 0, Running: false };
            block.Text = !rule.Enabled ? "Paused · no new files will be processed" : status == null ? "Ready to watch while Fliquora is running" :
                status.Running ? "Processing files · progress is in Activity" : $"{status.Pending} files waiting · {status.Message}";
        }
    }
    private void Save(AutomationSettings settings)
    {
        try { _store.Save(settings); ShowTab(_tab); _message.Text = "Saved on this PC. You can change this anytime."; }
        catch (Exception ex) { _message.Text = ex.Message; }
    }
    private void ShowTab(int index)
    {
        _tab = index; _folderStatus.Clear(); _folderRun.Clear();
        for (int i = 0; i < _tabs.Count; i++)
        {
            _tabs[i].SetResourceReference(Control.BackgroundProperty, i == index ? "AccentSoftBrush" : "PanelBrush");
            _tabs[i].SetResourceReference(Control.ForegroundProperty, i == index ? "AccentBrush" : "TextBrush");
        }
        _content.Content = index switch { 0 => Actions(), 1 => Folders(), _ => Wheel() };
    }
    private static ScrollViewer Scroll(Panel panel) => new() { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(0, 0, 8, 0) };
    private static FrameworkElement StepSummary(RecipeDefinition recipe)
    {
        var list = new StackPanel { Margin = new Thickness(0, 2, 0, 12) };
        for (int index = 0; index < recipe.Steps.Count; index++)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            var number = new TextBlock { Text = (index + 1).ToString(), Width = 23, FontSize = 11, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            number.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush"); row.Children.Add(number);
            var text = WorkflowForms.Text(WorkflowPresentation.Step(recipe.Steps[index]), 12); text.Margin = new Thickness(0); row.Children.Add(text); list.Children.Add(row);
        }
        return list;
    }
    private void EditAction(RecipeDefinition recipe)
    {
        var edited = RecipeEditorWindow.Edit(this, recipe); if (edited == null) return;
        var settings = _store.Settings.Copy(); settings.Recipes.RemoveAll(r => r.Id == edited.Id); settings.Recipes.Add(edited); Save(settings);
    }
    private async Task RunAction(RecipeDefinition recipe, Button button)
    {
        var picker = new OpenFileDialog { Multiselect = true, Title = "Choose files — " + recipe.Name };
        if (picker.ShowDialog(this) != true) return;
        string? unavailable = RecipeCapabilities.GetUnavailableReason(recipe, picker.FileNames);
        if (unavailable != null) { _message.Text = unavailable; return; }
        button.IsEnabled = false;
        try
        {
            _message.Text = "Processing copies · follow progress in Activity";
            var jobs = await _queue.EnqueueBatchAsync(picker.FileNames, new("recipe:" + recipe.Id, recipe.Name, recipe.Name, isTool: true) { Recipe = recipe.Copy() });
            _message.Text = jobs.All(j => j.Status == JobStatus.Completed) ? "Done. Find your finished copies in Activity → Open result." : jobs.First(j => j.Status != JobStatus.Completed).ErrorMessage;
        }
        catch (Exception ex) { _message.Text = ex.Message; }
        finally { button.IsEnabled = true; }
    }
    private FrameworkElement Actions()
    {
        var panel = new StackPanel();
        panel.Children.Add(WorkflowForms.Text("Run a workflow when you need it", 21));
        panel.Children.Add(WorkflowForms.Text("An action can contain several steps. Choose files, then run it once from Tools or from here.", muted: true));
        if (_store.Settings.Recipes.Count > 0)
        {
            panel.Children.Add(WorkflowForms.Text("Your saved actions", 18));
            foreach (var recipe in _store.Settings.Recipes)
            {
                var body = new StackPanel(); var name = WorkflowForms.Text(recipe.Name, 16); name.FontWeight = FontWeights.SemiBold; body.Children.Add(name);
                body.Children.Add(StepSummary(recipe));
                body.Children.Add(WorkflowForms.Text(WorkflowPresentation.Inputs(recipe) + "  ·  " + WorkflowPresentation.Output(recipe), 12));
                var buttons = new WrapPanel(); body.Children.Add(buttons);
                var run = WorkflowForms.Button("Run with files…", () => { }, true); run.Click += async (_, _) => await RunAction(recipe, run); buttons.Children.Add(run);
                buttons.Children.Add(WorkflowForms.Button("Edit steps", () => EditAction(recipe)));
                buttons.Children.Add(WorkflowForms.Button("Use with a folder", () => { ShowTab(1); EditFolder(null, recipe.Id); }));
                var more = new Button { Content = "More", Margin = new Thickness(0, 0, 8, 8) }; var menu = new ContextMenu(); more.ContextMenu = menu;
                var duplicate = new MenuItem { Header = "Duplicate action" }; duplicate.Click += (_, _) => { var copy = recipe.Copy(); copy.Id = Guid.NewGuid().ToString("N"); copy.Name = recipe.Name[..Math.Min(50, recipe.Name.Length)] + " copy"; EditAction(copy); }; menu.Items.Add(duplicate);
                var delete = new MenuItem { Header = "Delete action" }; delete.Click += (_, _) =>
                {
                    if (_store.Settings.WatchFolders.Any(r => r.GetRecipeIds().Contains(recipe.Id))) { _message.Text = "This action is used by a folder. Change or remove that folder rule first."; return; }
                    var settings = _store.Settings.Copy(); settings.Recipes.RemoveAll(r => r.Id == recipe.Id); Save(settings);
                }; menu.Items.Add(delete); more.Click += (_, _) => { menu.PlacementTarget = more; menu.IsOpen = true; }; buttons.Children.Add(more);
                panel.Children.Add(WorkflowForms.Card(body));
            }
        }
        panel.Children.Add(WorkflowForms.Text(_store.Settings.Recipes.Count == 0 ? "What do you want to get done?" : "Add another useful action", 18));
        panel.Children.Add(WorkflowForms.Text("Start with an example. Review the steps and settings before you save it.", muted: true));
        var cards = new Grid(); cards.ColumnDefinitions.Add(new()); cards.ColumnDefinitions.Add(new()); cards.RowDefinitions.Add(new() { Height = GridLength.Auto }); cards.RowDefinitions.Add(new() { Height = GridLength.Auto }); panel.Children.Add(cards);
        void Template(int index, string title, string description, string example, string button, Func<RecipeDefinition> create)
        {
            var body = new StackPanel(); var heading = WorkflowForms.Text(title, 16); heading.FontWeight = FontWeights.SemiBold; body.Children.Add(heading);
            body.Children.Add(WorkflowForms.Text(description, 12, true)); body.Children.Add(WorkflowForms.Text(example, 12)); body.Children.Add(WorkflowForms.Button(button, () => EditAction(create()), true));
            var card = WorkflowForms.Card(body); card.Margin = new Thickness(index % 2 == 0 ? 0 : 6, 0, index % 2 == 0 ? 6 : 0, 12); Grid.SetRow(card, index / 2); Grid.SetColumn(card, index % 2); cards.Children.Add(card);
        }
        Template(0, "Photos ready to share", "Smaller photos, no GPS details, one package to send.", "20 photos → resized WebP copies → one ZIP", "Set up photos", WorkflowPresentation.Photos);
        Template(1, "Photos to searchable PDF", "Combine photos, then recognize Arabic and English text.", "Photos → one PDF → recognize text (OCR)", "Set up PDF + OCR", WorkflowPresentation.PhotosToSearchablePdf);
        Template(2, "Video under 20 MB", "Prepare a video for a service with an upload limit.", "Video → MP4 copy below your chosen size", "Set up video", WorkflowPresentation.Video);
        Template(3, "Build your own", "Choose the steps you repeat. Reuse them from Tools.", "Pick steps → review the result → save an action", "Choose steps", () => new() { Name = "My saved action" });
        return Scroll(panel);
    }
    private void EditFolder(WatchFolderRule? original, string? recipeId = null)
    {
        var rule = original ?? new() { Name = "My automatic folder", RecipeId = recipeId ?? _store.Settings.Recipes.FirstOrDefault()?.Id ?? "",
            InputDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Fliquora Inbox"),
            OutputDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Fliquora Results") };
        var result = WatchFolderEditor.Edit(this, rule, _store.Settings.Recipes, isNew: original == null); if (result == null) return;
        var settings = _store.Settings.Copy(); settings.Recipes = result.Recipes; settings.WatchFolders.RemoveAll(r => r.Id == result.Rule.Id); settings.WatchFolders.Add(result.Rule); Save(settings);
    }
    private FrameworkElement Folders()
    {
        var panel = new StackPanel(); panel.Children.Add(WorkflowForms.Text("Run workflows when files arrive", 21));
        panel.Children.Add(WorkflowForms.Text("Choose an input folder and one or more actions, in order. Fliquora runs their steps and saves the final copies in your results folder.", muted: true));
        if (_store.Settings.WatchFolders.Count == 0)
        {
            var example = new StackPanel(); example.Children.Add(WorkflowForms.Text("For example: photos for your website", 16));
            foreach (var text in new[] { "1   Put photos in your Inbox folder", "2   Your saved action resizes them and saves WebP copies", "3   Collect finished files from your Results folder" }) example.Children.Add(WorkflowForms.Text(text));
            example.Children.Add(WorkflowForms.Text("Originals stay in Inbox. Nothing is uploaded.", 12, true)); panel.Children.Add(WorkflowForms.Card(example, true));
        }
        panel.Children.Add(WorkflowForms.Button("Set up automatic folder", () => EditFolder(null), true));
        foreach (var rule in _store.Settings.WatchFolders)
        {
            var body = new StackPanel(); var heading = WorkflowForms.Text(rule.Name, 16); heading.FontWeight = FontWeights.SemiBold; body.Children.Add(heading);
            body.Children.Add(WorkflowForms.Text("INPUT FOLDER", 10, true)); body.Children.Add(WorkflowForms.Text(rule.InputDirectory, 12));
            RecipeDefinition? combined = null;
            try { combined = FolderActions.Resolve(rule, _store.Settings.Recipes); } catch (ArgumentException ex) { body.Children.Add(WorkflowForms.Text(ex.Message, 12)); }
            if (combined != null) body.Children.Add(StepSummary(combined));
            body.Children.Add(WorkflowForms.Text("RESULTS FOLDER", 10, true)); body.Children.Add(WorkflowForms.Text(rule.OutputDirectory, 12));
            body.Children.Add(WorkflowForms.Text(rule.ManualBatch ? "Waits for you to click Process waiting files. Use this to combine a whole set into one ZIP / PDF." : "Runs as new files arrive. Copies are saved in the output folder.", 12));
            var status = WorkflowForms.Text("", 12, true); _folderStatus[rule.Id] = status; body.Children.Add(status);
            var buttons = new WrapPanel(); body.Children.Add(buttons);
            buttons.Children.Add(WorkflowForms.Button("Open results", () => OpenFolder(rule.OutputDirectory)));
            buttons.Children.Add(WorkflowForms.Button("Edit workflow", () => EditFolder(rule)));
            var run = WorkflowForms.Button("Process waiting files", () => { _watch.RunPending(rule.Id); _message.Text = "Checking waiting files · follow progress in Activity."; });
            _folderRun[rule.Id] = run; buttons.Children.Add(run);
            var more = new Button { Content = "More", Margin = new Thickness(0, 0, 8, 8) }; var menu = new ContextMenu();
            var input = new MenuItem { Header = "Open input folder" }; input.Click += (_, _) => OpenFolder(rule.InputDirectory); menu.Items.Add(input);
            var pause = new MenuItem { Header = rule.Enabled ? "Pause workflow" : "Resume workflow" }; pause.Click += (_, _) => { var settings = _store.Settings.Copy(); settings.WatchFolders.Single(r => r.Id == rule.Id).Enabled = !rule.Enabled; Save(settings); }; menu.Items.Add(pause);
            var remove = new MenuItem { Header = "Remove folder rule" }; remove.Click += (_, _) => { var settings = _store.Settings.Copy(); settings.WatchFolders.RemoveAll(r => r.Id == rule.Id); Save(settings); }; menu.Items.Add(remove);
            more.Click += (_, _) => { menu.PlacementTarget = more; menu.IsOpen = true; }; buttons.Children.Add(more);
            panel.Children.Add(WorkflowForms.Card(body));
        }
        RefreshStatus(); return Scroll(panel);
    }
    private void OpenFolder(string path)
    { try { if (!Directory.Exists(path)) { _message.Text = "This folder is missing. Edit the rule to choose another folder."; return; } Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch (Exception ex) { _message.Text = ex.Message; } }
    private FrameworkElement Wheel()
    {
        var panel = new StackPanel(); panel.Children.Add(WorkflowForms.Text("Keep the actions you actually use.", 19));
        panel.Children.Add(WorkflowForms.Text("Choose a wheel and a file type. Checked actions stay visible. Put your favorites at the top.", muted: true));
        var modes = WorkflowForms.Choices(new[] { "Convert", "Tools", "Actions", "Print" }, "Tools"); var types = WorkflowForms.Choices(new[] { "Photos", "Video", "Audio", "PDF", "Word", "Excel", "PowerPoint" });
        var filters = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 12) }; var modePanel = new StackPanel { Margin = new Thickness(0, 0, 12, 0) }; WorkflowForms.Label(modePanel, "Which wheel?", modes); var typePanel = new StackPanel(); WorkflowForms.Label(typePanel, "For which files?", types); filters.Children.Add(modePanel); filters.Children.Add(typePanel); panel.Children.Add(filters);
        var preview = WorkflowForms.Text("", 12); panel.Children.Add(WorkflowForms.Card(preview, true));
        var list = new ListBox { Height = 230 }; list.SetResourceReference(StyleProperty, "WorkflowList"); panel.Children.Add(list);
        var draft = _store.Settings.Copy();
        WheelType Mode() => modes.SelectedIndex switch { 0 => WheelType.Conversions, 2 => WheelType.Actions, 3 => WheelType.Print, _ => WheelType.Tools };
        WheelCustomization Prefs() { if (!draft.Wheels.TryGetValue(Mode(), out var prefs)) draft.Wheels[Mode()] = prefs = new(); return prefs; }
        void Preview() { var names = list.Items.Cast<CheckBox>().Where(c => c.IsChecked == true).Take(6).Select(c => c.Content?.ToString()).ToArray(); preview.Text = names.Length == 0 ? "This wheel will have no visible actions for this file type." : "FIRST PAGE OF YOUR WHEEL\n" + string.Join("  ·  ", names); }
        void Render()
        {
            string extension = types.SelectedIndex switch { 1 => "mp4", 2 => "mp3", 3 => "pdf", 4 => "docx", 5 => "xlsx", 6 => "pptx", _ => "png" };
            var prefs = Prefs(); var visible = draft.Copy(); visible.Wheels.Remove(Mode());
            var targets = RecipeCapabilities.Customize(FliquoraCatalog.GetTargets(new[] { "preview." + extension }, Mode()), Mode(), visible, new[] { "preview." + extension });
            targets = targets.OrderBy(t => { int i = prefs.Order.IndexOf(t.Id); return i < 0 ? int.MaxValue : i; }).ToList(); list.Items.Clear();
            foreach (var target in targets)
            {
                var check = new CheckBox { Content = target.Name, IsChecked = !prefs.Hidden.Contains(target.Id), Tag = target.Id, Margin = new Thickness(8, 6, 0, 6) };
                check.PreviewMouseDown += (_, _) => list.SelectedItem = check; check.GotKeyboardFocus += (_, _) => list.SelectedItem = check;
                check.Checked += (_, _) => { prefs.Hidden.Remove(target.Id); Preview(); }; check.Unchecked += (_, _) => { if (!prefs.Hidden.Contains(target.Id)) prefs.Hidden.Add(target.Id); Preview(); }; list.Items.Add(check);
            }
            Preview(); if (list.Items.Count > 0) list.SelectedIndex = 0;
        }
        modes.SelectionChanged += (_, _) => Render(); types.SelectionChanged += (_, _) => Render(); Render();
        var actions = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) }; panel.Children.Add(actions);
        void Move(int direction)
        {
            int i = list.SelectedIndex, j = i + direction; if (i < 0 || j < 0 || j >= list.Items.Count) return;
            var ids = list.Items.Cast<CheckBox>().Select(c => (string)c.Tag).ToList(); (ids[i], ids[j]) = (ids[j], ids[i]);
            var prefs = Prefs(); prefs.Order = ids.Concat(prefs.Order.Where(id => !ids.Contains(id))).ToList(); Render(); list.SelectedIndex = j;
        }
        actions.Children.Add(WorkflowForms.Button("Move up", () => Move(-1))); actions.Children.Add(WorkflowForms.Button("Move down", () => Move(1)));
        actions.Children.Add(WorkflowForms.Button("Reset wheel", () => { draft.Wheels.Remove(Mode()); Render(); }));
        actions.Children.Add(WorkflowForms.Button("Save wheel", () => { var settings = _store.Settings.Copy(); settings.Wheels = draft.Wheels; Save(settings); }, true));
        panel.Children.Add(WorkflowForms.Text("Saved actions appear on Tools only when every step supports the selected files.", 12, true)); return Scroll(panel);
    }
}
