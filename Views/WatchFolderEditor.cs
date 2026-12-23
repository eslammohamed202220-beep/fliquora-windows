using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Fliquora.Core.Models;
using Fliquora.Core.Services;

namespace Fliquora.Desktop.Views;

internal sealed record WatchFolderEditResult(WatchFolderRule Rule, List<RecipeDefinition> Recipes);

internal static class WatchFolderEditor
{
    public static WatchFolderEditResult? Edit(Window owner, WatchFolderRule original, IReadOnlyList<RecipeDefinition> recipes, bool isNew = false)
    {
        var rule = System.Text.Json.JsonSerializer.Deserialize<WatchFolderRule>(System.Text.Json.JsonSerializer.Serialize(original))!;
        var draft = recipes.Select(r => r.Copy()).ToList();
        var selectedIds = rule.GetRecipeIds().ToList();
        int page = 0;
        var window = WorkflowForms.Dialog("Build a folder workflow", out var body, out var error, out var save, "Next", 740); window.Height = 740; window.Owner = owner;
        var progress = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(0, 0, 0, 18) }; body.Children.Add(progress);
        var pageLabels = new[] { "1  Folders", "2  Actions", "3  Review" }.Select(label => WorkflowForms.Text(label, 13)).ToArray();
        foreach (var label in pageLabels) progress.Children.Add(label);
        var pages = new[] { new StackPanel(), new StackPanel(), new StackPanel() };
        foreach (var panel in pages) body.Children.Add(panel);
        pages[0].Children.Add(WorkflowForms.Text("Choose where files arrive and where finished copies go. You'll choose the steps next.", muted: true));
        var name = new TextBox { Text = rule.Name }; WorkflowForms.Label(pages[0], "Workflow name", name);
        var paths = new StackPanel();
        TextBox Folder(string label, string value)
        {
            paths.Children.Add(WorkflowForms.Text(label, 12, true));
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) }; var input = new TextBox { Text = value, ToolTip = "Choose an existing folder or enter a new path" };
            var browse = WorkflowForms.Button("Choose…", () => { var picker = new OpenFolderDialog { Title = label }; if (picker.ShowDialog(window) == true) input.Text = picker.FolderName; });
            DockPanel.SetDock(browse, Dock.Right); row.Children.Add(browse); row.Children.Add(input); paths.Children.Add(row); return input;
        }
        paths.Children.Add(WorkflowForms.Text("1. Choose the folders", 16));
        var source = Folder("New files arrive here", rule.InputDirectory);
        var destination = Folder("Finished results go here", rule.OutputDirectory);
        paths.Children.Add(WorkflowForms.Text("New paths are created only after the final review. Originals stay in the input folder.", 12, true)); pages[0].Children.Add(WorkflowForms.Card(paths));
        var actionsBody = new StackPanel(); actionsBody.Children.Add(WorkflowForms.Text("2. Choose what happens, in order", 16));
        actionsBody.Children.Add(WorkflowForms.Text("Add one or more saved actions. Each action receives the previous action's results. Only the final files are saved.", 12, true));
        var selected = new ListBox { MinHeight = 48, MaxHeight = 140, Margin = new Thickness(0, 0, 0, 8) };
        selected.SetResourceReference(FrameworkElement.StyleProperty, "WorkflowList"); actionsBody.Children.Add(selected);
        var selectedSteps = WorkflowForms.Text("", 12, true); actionsBody.Children.Add(selectedSteps);
        var controls = new WrapPanel(); actionsBody.Children.Add(controls);
        var change = WorkflowForms.Button("Edit steps", () => { }); var up = WorkflowForms.Button("Move up", () => { }); var down = WorkflowForms.Button("Move down", () => { });
        var remove = WorkflowForms.Button("Remove", () => { });
        controls.Children.Add(change); controls.Children.Add(up); controls.Children.Add(down); controls.Children.Add(remove);
        actionsBody.Children.Add(WorkflowForms.Text("Editing a saved action also updates other folders that use it.", 11, true));
        var pickerRow = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var available = new ComboBox { MinWidth = 200, Margin = new Thickness(0, 0, 10, 8) };
        var add = WorkflowForms.Button("Add action", () => { });
        DockPanel.SetDock(add, Dock.Right); pickerRow.Children.Add(add); pickerRow.Children.Add(available); actionsBody.Children.Add(pickerRow);
        var noMoreActions = WorkflowForms.Text("", 12, true); actionsBody.Children.Add(noMoreActions);
        var createButtons = new WrapPanel(); actionsBody.Children.Add(createButtons);
        var create = WorkflowForms.Button("Create a new action…", () => { }); createButtons.Children.Add(create);
        var example = WorkflowForms.Button("Use PDF + OCR example", () => { }); createButtons.Children.Add(example);
        pages[1].Children.Add(WorkflowForms.Card(actionsBody));
        var when = new StackPanel(); when.Children.Add(WorkflowForms.Text("Choose when these steps run", 16));
        var automatic = new RadioButton { Content = "Automatically, as files arrive", GroupName = "When", Margin = new Thickness(0, 4, 0, 8) };
        var batch = new RadioButton { Content = "Wait until I click Process waiting files", GroupName = "When", Margin = new Thickness(0, 0, 0, 8) };
        when.Children.Add(automatic); when.Children.Add(batch);
        var timing = WorkflowForms.Text("", 12, true); when.Children.Add(timing); pages[2].Children.Add(WorkflowForms.Card(when));
        var reviewPaths = WorkflowForms.Text("", 12); pages[2].Children.Add(reviewPaths);
        var summary = WorkflowForms.Text("", 13); pages[2].Children.Add(WorkflowForms.Card(summary, true));
        var details = new StackPanel();
        var extensions = new TextBox { Text = rule.Extensions }; WorkflowForms.Label(details, "File types to watch · for example .jpg,.png or *", extensions);
        var subdirectories = new CheckBox { Content = "Include subfolders", IsChecked = rule.IncludeSubdirectories }; details.Children.Add(subdirectories);
        var existing = new CheckBox { Content = "Include files already in the input folder", IsChecked = rule.ProcessExisting }; details.Children.Add(existing);
        var enabled = new CheckBox { Content = "Start watching after I save", IsChecked = rule.Enabled }; details.Children.Add(enabled);
        pages[2].Children.Add(new Expander { Header = "More options", Content = details, Margin = new Thickness(0, 4, 0, 4) });
        var back = WorkflowForms.Button("Back", () => { }); back.Margin = new Thickness(0, 0, 8, 0);
        ((StackPanel)save.Parent).Children.Insert(0, back);
        bool automaticSelection = false;
        up.Click += (_, _) => Move(-1); down.Click += (_, _) => Move(1);
        remove.Click += (_, _) => { int i = selected.SelectedIndex; if (i >= 0) { selectedIds.RemoveAt(i); Refresh(i - 1); } };
        add.Click += (_, _) => { if (available.SelectedItem is RecipeDefinition recipe && !selectedIds.Contains(recipe.Id)) { selectedIds.Add(recipe.Id); Refresh(selectedIds.Count - 1); } };
        create.Click += (_, _) =>
        {
            var action = RecipeEditorWindow.Edit(window, new() { Name = "Steps for " + rule.Name[..Math.Min(40, rule.Name.Length)] });
            if (action == null) return; draft.Add(action); selectedIds.Add(action.Id); Refresh(selectedIds.Count - 1);
        };
        example.Click += (_, _) =>
        {
            var action = RecipeEditorWindow.Edit(window, WorkflowPresentation.PhotosToSearchablePdf());
            if (action == null) return; draft.Add(action); selectedIds.Clear(); selectedIds.Add(action.Id); Refresh();
        };
        RecipeDefinition? Composed()
        {
            try { rule.SetRecipeIds(selectedIds); return FolderActions.Resolve(rule, draft); }
            catch (ArgumentException ex) { error.Text = ex.Message; return null; }
        }
        void Explain(bool recommend = false)
        {
            error.Text = "";
            var combined = selectedIds.Count > 0 ? Composed() : null;
            if (recommend && combined != null)
            {
                bool combine = combined.Steps.Any(s => s.Kind is RecipeStepKind.Zip or RecipeStepKind.ImagesToPdf or RecipeStepKind.ScanPdf);
                automaticSelection = true; batch.IsChecked = combine; automatic.IsChecked = !combine; automaticSelection = false;
                if (isNew) extensions.Text = WorkflowPresentation.Extensions(combined);
            }
            timing.Text = batch.IsChecked == true ? "Recommended for one PDF or ZIP from a whole set. Add all files first, then click Process waiting files." : "New ready files trigger these steps while Fliquora is running.";
            summary.Text = combined == null ? "Add an action to see the result." : "START WITH   " + WorkflowPresentation.Inputs(combined) + "\nRESULT   " + WorkflowPresentation.Output(combined) + "\nOriginals are kept. Only final results go to the output folder.";
            save.IsEnabled = page == 0 || combined != null;
        }
        void ShowPage(int next)
        {
            page = next;
            for (int index = 0; index < pages.Length; index++)
            {
                pages[index].Visibility = index == page ? Visibility.Visible : Visibility.Collapsed;
                pageLabels[index].SetResourceReference(TextBlock.ForegroundProperty, index == page ? "AccentBrush" : "MutedBrush");
                pageLabels[index].FontWeight = index == page ? FontWeights.SemiBold : FontWeights.Normal;
            }
            back.Visibility = page > 0 ? Visibility.Visible : Visibility.Collapsed;
            save.Content = page == 2 ? "Save folder workflow" : "Next";
            reviewPaths.Text = "INPUT   " + rule.InputDirectory + "\nRESULTS   " + rule.OutputDirectory;
            Explain(); window.UpdateLayout();
            if (body.Parent is ScrollViewer scroll) scroll.ScrollToTop();
        }
        void ReadFolders()
        {
            rule.Name = name.Text.Trim();
            if (!Path.IsPathFullyQualified(source.Text.Trim()) || !Path.IsPathFullyQualified(destination.Text.Trim())) throw new ArgumentException("Choose both folders, or enter their full paths.");
            rule.InputDirectory = Path.GetFullPath(source.Text.Trim()); rule.OutputDirectory = Path.GetFullPath(destination.Text.Trim());
            if (WatchFolderService.IsInside(rule.OutputDirectory, rule.InputDirectory)) throw new ArgumentException("Choose a separate results folder outside the input folder.");
            WatchFolderService.ValidateRule(rule, requireInput: false);
        }
        void Selection()
        {
            int i = selected.SelectedIndex;
            change.IsEnabled = remove.IsEnabled = i >= 0; up.IsEnabled = i > 0; down.IsEnabled = i >= 0 && i < selectedIds.Count - 1;
            var action = i >= 0 ? draft.FirstOrDefault(r => r.Id == selectedIds[i]) : null;
            selectedSteps.Text = action == null ? "Choose an action below, or create a new one here." : WorkflowPresentation.Steps(action);
        }
        void Refresh(int index = 0)
        {
            selected.ItemsSource = selectedIds.Select((id, i) => $"{i + 1}. {draft.FirstOrDefault(r => r.Id == id)?.Name ?? "Missing action"}").ToArray();
            selected.SelectedIndex = Math.Clamp(index, -1, selectedIds.Count - 1); Selection();
            bool CanAppend(RecipeDefinition action)
            {
                var proposed = rule.Copy(); proposed.SetRecipeIds(selectedIds.Append(action.Id));
                try { _ = FolderActions.Resolve(proposed, draft); return true; } catch (ArgumentException) { return false; }
            }
            var remaining = draft.Where(r => !selectedIds.Contains(r.Id)).ToArray();
            available.ItemsSource = remaining.Where(CanAppend).ToArray();
            available.SelectedIndex = available.Items.Count > 0 ? 0 : -1; add.IsEnabled = available.Items.Count > 0;
            selected.Visibility = controls.Visibility = selectedIds.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            pickerRow.Visibility = available.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            noMoreActions.Visibility = available.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            bool endsWithZip = selectedIds.Count > 0 && draft.FirstOrDefault(r => r.Id == selectedIds.Last())?.Steps.LastOrDefault()?.Kind == RecipeStepKind.Zip;
            noMoreActions.Text = draft.Count == 0 ? "No saved actions yet. Create one below, or use the PDF + OCR example." :
                endsWithZip ? "ZIP finishes a workflow. To add more actions, edit the steps and remove the final ZIP first." :
                remaining.Length > 0 ? "The remaining saved actions do not match these results. Edit the steps, or create a compatible action." : "All your saved actions have been added. Edit their steps or create another action.";
            create.IsEnabled = !endsWithZip;
            example.Content = selectedIds.Count == 0 ? "Use PDF + OCR example" : "Replace with PDF + OCR";
            example.ToolTip = "Start this folder with the PDF + OCR example. Your other saved actions are kept.";
            if (selectedIds.Count == 0) create.SetResourceReference(FrameworkElement.StyleProperty, "PrimaryButton"); else create.ClearValue(FrameworkElement.StyleProperty);
            Explain(recommend: true);
        }
        void Move(int direction)
        {
            int i = selected.SelectedIndex, j = i + direction; if (i < 0 || j < 0 || j >= selectedIds.Count) return;
            (selectedIds[i], selectedIds[j]) = (selectedIds[j], selectedIds[i]); Refresh(j);
        }
        selected.SelectionChanged += (_, _) => Selection();
        change.Click += (_, _) =>
        {
            int i = selected.SelectedIndex; if (i < 0) return; var current = draft.FirstOrDefault(r => r.Id == selectedIds[i]); if (current == null) return;
            var edited = RecipeEditorWindow.Edit(window, current); if (edited == null) return;
            draft[draft.FindIndex(r => r.Id == current.Id)] = edited; Refresh(i);
        };
        automatic.Checked += (_, _) => { if (!automaticSelection) Explain(); }; batch.Checked += (_, _) => { if (!automaticSelection) Explain(); };
        Refresh();
        if (!isNew) { automaticSelection = true; batch.IsChecked = original.ManualBatch; automatic.IsChecked = !original.ManualBatch; automaticSelection = false; Explain(); }
        back.Click += (_, _) => ShowPage(Math.Max(0, page - 1));
        ShowPage(0);
        save.Click += (_, _) =>
        {
            try
            {
                if (page == 0) { ReadFolders(); ShowPage(1); return; }
                rule.SetRecipeIds(selectedIds); _ = FolderActions.Resolve(rule, draft);
                if (page == 1) { ShowPage(2); return; }
                ReadFolders();
                rule.Extensions = extensions.Text.Trim(); rule.ManualBatch = batch.IsChecked == true;
                rule.IncludeSubdirectories = subdirectories.IsChecked == true; rule.ProcessExisting = existing.IsChecked == true; rule.Enabled = enabled.IsChecked == true;
                WatchFolderService.ValidateRule(rule, requireInput: false);
                Directory.CreateDirectory(rule.InputDirectory); Directory.CreateDirectory(rule.OutputDirectory); WatchFolderService.ValidateRule(rule);
                window.DialogResult = true;
            }
            catch (Exception ex) { error.Text = ex.Message; }
        };
        return window.ShowDialog() == true ? new(rule, draft) : null;
    }
}
