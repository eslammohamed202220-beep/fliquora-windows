using System.Windows;
using System.Windows.Controls;
using Fliquora.Core.Models;
using Fliquora.Core.Services;

namespace Fliquora.Desktop.Views;

internal static class RecipeEditorWindow
{
    public static RecipeDefinition? Edit(Window owner, RecipeDefinition original)
    {
        var recipe = original.Copy();
        var kind = new ComboBox();
        RecipeStep NextStep(RecipeStepKind nextKind)
        {
            var step = new RecipeStep { Kind = nextKind, Ocr = nextKind == RecipeStepKind.ScanPdf, Format = nextKind == RecipeStepKind.ConvertMedia ? "mp4" : "webp" };
            if (nextKind == RecipeStepKind.ConvertMedia)
            {
                var candidate = recipe.Copy(); candidate.Steps.Add(step);
                if (!RecipeCapabilities.CanCompose(candidate, Array.Empty<string>())) step.Format = "mp3";
            }
            return step;
        }
        var dialog = WorkflowForms.Dialog("Create a saved action", out var body, out var error, out var save, "Save action", 700); dialog.Height = 760; dialog.Owner = owner;
        body.Children.Add(WorkflowForms.Text("Add as many compatible steps as you need. Each step uses the previous step's result. You run this action when you choose files.", muted: true));
        var name = new TextBox { Text = recipe.Name }; WorkflowForms.Label(body, "Name shown on your wheel", name);
        var onWheel = new CheckBox { Content = "Add this action to Tools for compatible files", IsChecked = recipe.ShowOnWheel }; body.Children.Add(onWheel);
        body.Children.Add(WorkflowForms.Text("WHAT WILL HAPPEN", 12, true));
        var list = new ListBox { MinHeight = 55, MaxHeight = 190, Margin = new Thickness(0, 0, 0, 10) }; list.SetResourceReference(FrameworkElement.StyleProperty, "WorkflowList"); body.Children.Add(list);
        var empty = WorkflowForms.Text("No steps yet. Choose your first step below.", 13, true); body.Children.Add(empty);
        var result = WorkflowForms.Text("", 13); body.Children.Add(WorkflowForms.Card(result, true));
        Button? edit = null, remove = null, up = null, down = null;
        void Selection()
        {
            int i = list.SelectedIndex;
            if (edit != null) edit.IsEnabled = i >= 0;
            if (remove != null) remove.IsEnabled = i >= 0;
            if (up != null) up.IsEnabled = i > 0;
            if (down != null) down.IsEnabled = i >= 0 && i < recipe.Steps.Count - 1;
        }
        void Refresh(int index = 0)
        {
            list.ItemsSource = recipe.Steps.Select((s, i) => $"{i + 1}    {WorkflowPresentation.Step(s)}").ToArray(); list.SelectedIndex = Math.Clamp(index, -1, recipe.Steps.Count - 1);
            empty.Visibility = recipe.Steps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            string inputs = WorkflowPresentation.Inputs(recipe);
            result.Text = recipe.Steps.Count == 0 ? "For example: Photos → PDF → Recognize text (OCR). Add your first step below." : "START WITH   " + (inputs.Length == 0 ? "Review the order of these steps" : inputs) + "\nYOU GET   " + WorkflowPresentation.Output(recipe) + "\nOriginals are kept. Only the final results are saved.";
            Selection();
            foreach (ComboBoxItem choice in kind.Items)
            {
                var candidate = recipe.Copy(); var nextKind = (RecipeStepKind)choice.Tag;
                candidate.Steps.Add(NextStep(nextKind));
                choice.IsEnabled = RecipeCapabilities.CanCompose(candidate, Array.Empty<string>());
                choice.ToolTip = choice.IsEnabled ? "Add this step after the current results." : "This step cannot follow the current results. Image edits go before PDF creation; ZIP must be last.";
            }
            if (kind.SelectedItem is not ComboBoxItem current || !current.IsEnabled)
                kind.SelectedItem = kind.Items.Cast<ComboBoxItem>().FirstOrDefault(c => c.IsEnabled);
            try { if (recipe.Steps.Count > 0) RecipeCapabilities.Validate(recipe); error.Text = ""; }
            catch (ArgumentException ex) { error.Text = ex.Message; }
        }
        list.SelectionChanged += (_, _) => Selection();
        var buttons = new WrapPanel(); body.Children.Add(buttons);
        edit = WorkflowForms.Button("Change settings", () => { int i = list.SelectedIndex; if (i < 0) return; var step = RecipeStepEditor.Edit(dialog, recipe.Steps[i]); if (step != null) { recipe.Steps[i] = step; Refresh(i); } }); buttons.Children.Add(edit);
        remove = WorkflowForms.Button("Remove step", () => { int i = list.SelectedIndex; if (i >= 0) { recipe.Steps.RemoveAt(i); Refresh(Math.Min(i, recipe.Steps.Count - 1)); } }); buttons.Children.Add(remove);
        void Move(int direction) { int i = list.SelectedIndex, j = i + direction; if (i < 0 || j < 0 || j >= recipe.Steps.Count) return; (recipe.Steps[i], recipe.Steps[j]) = (recipe.Steps[j], recipe.Steps[i]); Refresh(j); }
        up = WorkflowForms.Button("Move up", () => Move(-1)); down = WorkflowForms.Button("Move down", () => Move(1)); buttons.Children.Add(up); buttons.Children.Add(down);
        foreach (var k in Enum.GetValues<RecipeStepKind>()) kind.Items.Add(new ComboBoxItem { Content = RecipeStepEditor.KindName(k), Tag = k });
        kind.SelectedIndex = 0; WorkflowForms.Label(body, "Add another step", kind);
        body.Children.Add(WorkflowForms.Button("Add step", () =>
        {
            if (recipe.Steps.Count >= 12) { error.Text = "A saved action supports up to 12 steps."; return; }
            if (kind.SelectedItem is not ComboBoxItem choice || !choice.IsEnabled) { error.Text = "Change the order of your current steps before adding another one."; return; }
            var selectedKind = (RecipeStepKind)choice.Tag;
            var step = RecipeStepEditor.Edit(dialog, NextStep(selectedKind));
            if (step != null) { recipe.Steps.Add(step); Refresh(recipe.Steps.Count - 1); }
        }));
        Refresh();
        save.Click += (_, _) =>
        {
            try
            {
                recipe.Name = name.Text.Trim(); recipe.ShowOnWheel = onWheel.IsChecked == true; RecipeCapabilities.Validate(recipe);
                dialog.DialogResult = true;
            }
            catch (Exception ex) { error.Text = ex.Message; }
        };
        return dialog.ShowDialog() == true ? recipe : null;
    }
}
