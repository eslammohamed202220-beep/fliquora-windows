using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Fliquora.Core.Models;
using Fliquora.Core.Services;
using Fliquora.Desktop.Views;

namespace Fliquora.Desktop.Tests;

internal static class WorkflowUiChecks
{
    public static void Run()
    {
        string root = Path.Combine(Path.GetTempPath(), "FliquoraEditorUI_" + Guid.NewGuid().ToString("N"));
        var store = new AutomationStore(root); var queue = new JobQueueService(); using var watch = new WatchFolderService(queue, root);
        var manager = new AutomationWindow(store, watch, queue);
        try
        {
            manager.Show(); manager.UpdateLayout();
            Assert.DoesNotContain(Children<ListBox>(manager), list => list.Items.Count == 0);
            Assert.Contains(Children<TextBlock>(manager), text => text.Text.Contains("You choose the files"));
            var setupButton = Children<Button>(manager).Single(b => b.Content?.ToString() == "Set up photos");
            Assert.True(setupButton.ActualWidth < 240, "Template buttons should not stretch across the whole card.");
            Snapshot(manager, "saved-actions-empty");
            Fliquora.Desktop.UI.ThemeService.Apply("Dark"); manager.UpdateLayout(); Snapshot(manager, "saved-actions-dark");
            Fliquora.Desktop.UI.ThemeService.Apply("Light");
            manager.Height = 540; manager.Width = 790; manager.UpdateLayout(); Snapshot(manager, "saved-actions-compact");
            var done = Children<Button>(manager).Single(button => button.Content?.ToString() == "Done");
            Assert.True(done.TranslatePoint(new Point(0, 0), manager).Y + done.ActualHeight <= manager.ActualHeight);
            manager.Width = 1020; manager.Height = 760;
            Click(manager, "Automatic folders");
            Modal(() => Click(manager, "Set up automatic folder"), "Fliquora — Build a folder workflow", editor =>
            {
                Click(editor, "Next");
                Assert.False(Children<Button>(editor).Single(b => b.Content?.ToString() == "Next").IsEnabled);
                Modal(() => Click(editor, "Use PDF + OCR example"), "Fliquora — Create a saved action", action => Click(action, "Save action"));
                Assert.Single(Children<ListBox>(editor).Single().Items.Cast<object>());
                Assert.True(Children<Button>(editor).Single(b => b.Content?.ToString() == "Next").IsEnabled);
                editor.Close();
            });
            Assert.Empty(store.Settings.Recipes); Assert.Empty(store.Settings.WatchFolders); Click(manager, "Saved actions");
            Modal(() => Click(manager, "Choose steps"), "Fliquora — Create a saved action", recipe =>
            {
                Children<TextBox>(recipe).First().Text = "UI delivery";
                var kind = Children<ComboBox>(recipe).Single(); kind.SelectedIndex = 0;
                Modal(() => Click(recipe, "Add step"), "Fliquora — Configure Resize images", step =>
                {
                    var inputs = Children<TextBox>(step).ToArray(); inputs[0].Text = "320"; inputs[1].Text = "240"; Click(step, "Save");
                });
                kind.SelectedIndex = 1;
                Modal(() => Click(recipe, "Add step"), "Fliquora — Configure Convert images", step => { Children<ComboBox>(step).Single().SelectedItem = "webp"; Click(step, "Save"); });
                Assert.Equal(2, Children<ListBox>(recipe).Single().Items.Count); Snapshot(recipe, "recipe-editor"); Click(recipe, "Save action");
            });
            var saved = Assert.Single(store.Settings.Recipes); Assert.Equal("UI delivery", saved.Name); Assert.Equal(320, saved.Steps[0].Width); Assert.Equal("webp", saved.Steps[1].Format);
            Assert.Contains(".mp4", WorkflowPresentation.Extensions(WorkflowPresentation.Video()));
            Assert.Contains(".png", WorkflowPresentation.Extensions(WorkflowPresentation.Photos())); Assert.DoesNotContain(".mp4", WorkflowPresentation.Extensions(WorkflowPresentation.Photos()));
            Modal(() => Click(manager, "Set up photos"), "Fliquora — Create a saved action", recipe =>
            { Assert.Equal(5, Children<ListBox>(recipe).Single().Items.Count); Assert.Contains(Children<TextBlock>(recipe), t => t.Text.Contains("One ZIP")); Click(recipe, "Save action"); });
            Modal(() => { manager.UpdateLayout(); Children<Button>(manager).Last(b => b.Content?.ToString() == "Use with a folder").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }, "Fliquora — Build a folder workflow", editor =>
            { Click(editor, "Next"); Click(editor, "Next"); Assert.True(Children<RadioButton>(editor).Single(b => b.Content?.ToString() == "Wait until I click Process waiting files").IsChecked); editor.Close(); });
            Click(manager, "Saved actions");
            Click(manager, "Automatic folders"); Snapshot(manager, "automatic-folders-empty");
            Modal(() => Click(manager, "Set up automatic folder"), "Fliquora — Build a folder workflow", editor =>
            {
                var inputs = Children<TextBox>(editor).Where(input => input.IsVisible).ToArray(); inputs[0].Text = "UI inbox"; inputs[1].Text = Path.Combine(root, "Inbox"); inputs[2].Text = Path.Combine(root, "Results");
                inputs[2].Text = Path.Combine(root, "Inbox", "Results"); Click(editor, "Next");
                Assert.Contains(Children<TextBlock>(editor), text => text.Text.Contains("outside the input folder"));
                inputs[2].Text = Path.Combine(root, "Results");
                Snapshot(editor, "folder-choose-paths"); Click(editor, "Next");
                Click(editor, "Add action");
                Assert.Equal(2, Children<ListBox>(editor).Single().Items.Count);
                Snapshot(editor, "folder-editor"); Click(editor, "Next");
                Click(editor, "Back"); Assert.Equal(2, Children<ListBox>(editor).Single().Items.Count); Click(editor, "Next");
                Children<Expander>(editor).Single().IsExpanded = true; editor.UpdateLayout();
                Children<TextBox>(editor).Single(input => input.IsVisible).Text = ".png";
                Assert.False(Directory.Exists(Path.Combine(root, "Inbox"))); // No folders are created until final confirmation.
                Snapshot(editor, "folder-review"); Click(editor, "Save folder workflow");
            });
            var rule = Assert.Single(store.Settings.WatchFolders); Assert.True(Directory.Exists(rule.InputDirectory)); Assert.True(Directory.Exists(rule.OutputDirectory)); Assert.Equal(saved.Id, rule.RecipeId); Assert.Equal(2, rule.GetRecipeIds().Count);
            Assert.Equal(7, FolderActions.Resolve(rule, store.Settings.Recipes).Steps.Count);
            Click(manager, "Saved actions");
            Modal(() => Click(manager, "Set up PDF + OCR"), "Fliquora — Create a saved action", editor =>
            {
                Assert.Equal(2, Children<ListBox>(editor).Single().Items.Count);
                Assert.Contains(Children<TextBlock>(editor), text => text.Text.Contains("One PDF"));
                Assert.Contains(Children<ListBox>(editor).Single().Items.Cast<string>(), text => text.Contains("Arabic + English"));
                var choices = Children<ComboBox>(editor).Single().Items.Cast<ComboBoxItem>();
                Assert.False(choices.Single(item => (RecipeStepKind)item.Tag == RecipeStepKind.ResizeImage).IsEnabled);
                Assert.True(choices.Single(item => (RecipeStepKind)item.Tag == RecipeStepKind.ScanPdf).IsEnabled);
                Snapshot(editor, "pdf-ocr-action"); Click(editor, "Save action");
            });
            Assert.Equal(3, store.Settings.Recipes.Count);
            Click(manager, "Automatic folders");
            Modal(() => Click(manager, "Edit workflow"), "Fliquora — Build a folder workflow", editor =>
            {
                Click(editor, "Next");
                Assert.False(Children<Button>(editor).Single(button => button.Content?.ToString() == "Create a new action…").IsEnabled);
                Assert.Contains(Children<TextBlock>(editor), text => text.Text.Contains("ZIP finishes a workflow"));
                Modal(() => Click(editor, "Replace with PDF + OCR"), "Fliquora — Create a saved action", action => Click(action, "Save action"));
                Assert.Single(Children<ListBox>(editor).Single().Items.Cast<object>());
                Assert.True(Children<Button>(editor).Single(button => button.Content?.ToString() == "Next").IsEnabled);
                editor.Close();
            });
            Assert.Equal(3, store.Settings.Recipes.Count); Assert.Equal(2, store.Settings.WatchFolders.Single().GetRecipeIds().Count);
            Click(manager, "Saved actions");
            var pdfAction = store.Settings.Recipes.Last(); pdfAction.Steps.Add(new() { Kind = RecipeStepKind.Rename });
            Assert.Contains("One PDF", WorkflowPresentation.Output(pdfAction));
            var audioAction = new RecipeDefinition { Name = "Audio sequence", Steps = new() { new() { Kind = RecipeStepKind.ConvertMedia, Format = "mp3" } } };
            Modal(() => RecipeEditorWindow.Edit(manager, audioAction), "Fliquora — Create a saved action", editor =>
            {
                var combo = Children<ComboBox>(editor).Single();
                combo.SelectedItem = combo.Items.Cast<ComboBoxItem>().Single(item => (RecipeStepKind)item.Tag == RecipeStepKind.ConvertMedia);
                Assert.True(((ComboBoxItem)combo.SelectedItem).IsEnabled);
                Modal(() => Click(editor, "Add step"), "Fliquora — Configure Convert video or audio", step =>
                { Assert.Equal("mp3", Children<ComboBox>(step).Single().SelectedItem); Click(step, "Save"); });
                Assert.Equal(2, Children<ListBox>(editor).Single().Items.Count); editor.Close();
            });
            Assert.Single(audioAction.Steps); // Cancelled edits do not mutate the original action.
            string imagePath = Path.Combine(root, "preview.png"); using (var image = new ImageMagick.MagickImage(ImageMagick.MagickColors.Teal, 480, 320)) image.Write(imagePath);
            var compression = new TargetSizeWindow(new[] { imagePath }, new("targetSize", "Size", "Size", isTool: true));
            try
            {
                compression.Show(); PumpUntil(() => Children<Button>(compression).Any(b => b.Content?.ToString() == "Compress copies" && b.IsEnabled));
                Assert.Contains(Children<Image>(compression), i => i.Source != null); Assert.Equal(500 * 1024, compression.Result.TargetSizeBytes); Snapshot(compression, "target-size");
                var size = Children<TextBox>(compression).First(); size.Text = "0"; Assert.False(Children<Button>(compression).Single(b => b.Content?.ToString() == "Compress copies").IsEnabled);
                Click(compression, "Update preview"); PumpUntil(() => Children<TextBlock>(compression).Any(t => t.Text.Contains("positive target")));
                size.Text = "50"; Click(compression, "Update preview"); PumpUntil(() => Children<Button>(compression).Any(b => b.Content?.ToString() == "Compress copies" && b.IsEnabled)); Assert.Equal(50 * 1024, compression.Result.TargetSizeBytes);
            }
            finally { compression.Close(); }
            LiveTourChecks.Run(root);
        }
        finally { manager.Close(); Directory.Delete(root, true); }
    }
    private static void Click(Window window, string text) { window.UpdateLayout(); Children<Button>(window).Single(b => b.Content?.ToString() == text).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
    private static void Modal(Action open, string title, Action<Window> edit)
    {
        Exception? failure = null; var deadline = DateTime.UtcNow.AddSeconds(6); var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        timer.Tick += (_, _) =>
        {
            var dialog = Application.Current.Windows.Cast<Window>().FirstOrDefault(w => w.Title == title && w.IsVisible);
            if (dialog == null && DateTime.UtcNow < deadline) return;
            timer.Stop();
            try { Assert.NotNull(dialog); dialog.UpdateLayout(); edit(dialog); }
            catch (Exception ex) { failure = ex; dialog?.Close(); }
        };
        timer.Start(); try { open(); } finally { timer.Stop(); } if (failure != null) throw failure;
    }
    private static void PumpUntil(Func<bool> condition)
    {
        var frame = new DispatcherFrame(); var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) }; var deadline = DateTime.UtcNow.AddSeconds(8);
        timer.Tick += (_, _) => { if (condition() || DateTime.UtcNow > deadline) frame.Continue = false; }; timer.Start(); Dispatcher.PushFrame(frame); timer.Stop(); Assert.True(condition(), "The UI did not reach its expected state.");
    }
    private static void Snapshot(Window window, string name)
    {
        string? directory = Environment.GetEnvironmentVariable("FLIQUORA_UI_QA_DIR"); if (directory == null) return; Directory.CreateDirectory(directory); window.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32); bitmap.Render(window); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using var stream = File.Create(Path.Combine(directory, name + ".png")); encoder.Save(stream);
    }
    private static IEnumerable<T> Children<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) { var child = VisualTreeHelper.GetChild(root, i); if (child is T match) yield return match; foreach (var nested in Children<T>(child)) yield return nested; }
    }
}
