using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Fliquora.Desktop.Printing;
using Fliquora.Desktop.Views;

namespace Fliquora.Desktop.Tests;

internal static class PrintDeskChecks
{
    public static void Run()
    {
        string root = Path.Combine(Path.GetTempPath(), "FliquoraPrintDeskTest_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            string first = Path.Combine(root, "Lecture.pdf"), second = Path.Combine(root, "Photo.png");
            using (var document = new PdfSharp.Pdf.PdfDocument())
            {
                for (int i = 0; i < 7; i++) { var page = document.AddPage(); using var graphics = PdfSharp.Drawing.XGraphics.FromPdfPage(page); graphics.DrawRectangle(i % 2 == 0 ? PdfSharp.Drawing.XBrushes.Teal : PdfSharp.Drawing.XBrushes.Purple, 70, 70, 350, 520); }
                document.Save(first);
            }
            using (var image = new ImageMagick.MagickImage(ImageMagick.MagickColors.Red, 700, 900)) image.Write(second);
            var original = new[] { first, second }.Select(path => SHA256.HashData(File.ReadAllBytes(path))).ToArray();
            using (var grouping = new PrintBatch()) { var originalGroup = grouping.Add(new[] { first }, new())[0]; var addedGroup = grouping.Add(new[] { second }, new() { Copies = 3 })[0]; Assert.NotEqual(originalGroup.GroupId, addedGroup.GroupId); Assert.Equal(1, originalGroup.Options.Copies); Assert.Equal(3, addedGroup.Options.Copies); Assert.Empty(grouping.Add(new[] { first }, new())); }
            using (var batch = new PrintBatch())
            {
                var a = new PrintBatchItem { Path = first }; var b = new PrintBatchItem { Path = second }; batch.Items.Add(a); batch.Items.Add(b);
                WaitTask(batch.PrepareAsync(a, default)); WaitTask(batch.PrepareAsync(b, default)); Assert.Null(a.Error); Assert.Null(b.Error);
                var settings = new PrintOptions { Booklet = true, PerSide = 2, Landscape = true, NumberPages = true }; batch.Assign(new[] { a }, settings); settings.Copies = 99; Assert.Equal(1, a.Options.Copies); Assert.False(b.Options.Booklet);
                batch.Assign(new[] { b }, new() { PerSide = 4, Grayscale = true, Copies = 2, NumberPages = true }); Assert.NotEqual(a.GroupId, b.GroupId);
                var printer = PrintService.Printers().FirstOrDefault(p => p.Name == "Microsoft Print to PDF"); Assert.NotNull(printer);
                string paper = (printer.Papers.FirstOrDefault(p => p.Kind == System.Drawing.Printing.PaperKind.A4) ?? printer.Papers.First()).PaperName;
                string output = Path.Combine(root, "Output"); Directory.CreateDirectory(output);
                var bad = new PrintBatchItem { Path = Path.Combine(root, "bad.txt") }; File.WriteAllText(bad.Path, "not printable"); batch.Items.Add(bad); WaitTask(batch.PrepareAsync(bad, default)); Assert.NotNull(bad.Error);
                var preflight = batch.SendAsync(printer.Name, paper, output, null, default); Pump(() => preflight.IsCompleted); Assert.ThrowsAny<ArgumentException>(() => preflight.GetAwaiter().GetResult()); Assert.Empty(Directory.GetFiles(output));
                batch.Items.Remove(bad);
                b.Options.Booklet = true; // A later invalid group must not allow the first file to spool.
                var invalidGroup = batch.SendAsync(printer.Name, paper, output, null, default); Pump(() => invalidGroup.IsCompleted); Assert.ThrowsAny<ArgumentException>(() => invalidGroup.GetAwaiter().GetResult()); Assert.Empty(Directory.GetFiles(output)); Assert.False(a.Sent);
                b.Options.Booklet = false;
                WaitTask(batch.SendAsync(printer.Name, paper, output, new ImmediateProgress(_ => b.Options.Copies = 99), default)); Assert.True(a.Sent); Assert.True(b.Sent); Assert.Equal(2, Directory.GetFiles(output).Length);
                using (var imposed = PdfSharp.Pdf.IO.PdfReader.Open(a.Result!, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import)) { Assert.Equal(4, imposed.PageCount); Assert.True(imposed.Pages[0].Width.Point > imposed.Pages[0].Height.Point); }
                using (var photos = PdfSharp.Pdf.IO.PdfReader.Open(b.Result!, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import)) Assert.Equal(2, photos.PageCount);
                var reprint = batch.SendAsync(printer.Name, paper, output, null, default); Pump(() => reprint.IsCompleted); Assert.ThrowsAny<ArgumentException>(() => reprint.GetAwaiter().GetResult()); Assert.Equal(2, Directory.GetFiles(output).Length);
                string? qa = Environment.GetEnvironmentVariable("FLIQUORA_UI_QA_DIR"); if (!string.IsNullOrEmpty(qa)) { Directory.CreateDirectory(qa); File.Copy(a.Result!, Path.Combine(qa, "booklet-spooled.pdf"), true); File.Copy(b.Result!, Path.Combine(qa, "group-photo-spooled.pdf"), true); File.Copy(first, Path.Combine(qa, "desk-source.pdf"), true); File.Copy(second, Path.Combine(qa, "desk-photo.png"), true); }
            }
            Assert.Equal(original[0], SHA256.HashData(File.ReadAllBytes(first))); Assert.Equal(original[1], SHA256.HashData(File.ReadAllBytes(second)));
            var presetPrinter = PrintService.Printers().First(p => p.Name == "Microsoft Print to PDF");
            new PrintProfileStore(root).Remember(new() { Printer = presetPrinter.Name, Paper = presetPrinter.Papers.First().PaperName, Copies = 3, PerSide = 2 }, "Three copies");
            var desk = new PrintDeskWindow(new[] { first, second }, stateDirectory: root) { ShowActivated = false };
            try
            {
                desk.Show(); Pump(() => Button(desk, "Print all files").IsEnabled);
                Assert.Contains(All<TextBlock>(desk), t => t.Text.Contains("2 files · 2 prepared"));
                Snapshot(desk, "desk-start");
                var list = All<ListBox>(desk).Single(); Assert.Equal(2,list.Items.Count);
                Assert.DoesNotContain(All<Button>(desk),b=>b.Content?.ToString()=="Apply to selected files");
                var fields=All<TextBox>(desk).Where(t=>t.IsVisible).ToArray(); fields[0].Text="0";Assert.False(Button(desk,"Print all files").IsEnabled);
                fields[0].Text="2"; Assert.True(Button(desk,"Print all files").IsEnabled); Assert.All(list.Items.OfType<ListBoxItem>(),row=>Assert.Equal(2,((PrintBatchItem)row.Tag).Options.Copies));
                fields[1].Text="1-999";Assert.False(Button(desk,"Print all files").IsEnabled);fields[1].Text="";
                Click(desk,"Booklet");Assert.True(Button(desk,"Print all files").IsEnabled);Assert.All(list.Items.OfType<ListBoxItem>(),row=>Assert.True(((PrintBatchItem)row.Tag).Options.Booklet));
                All<CheckBox>(desk).Single(c=>c.Content?.ToString()=="Customize selected files").IsChecked=true;desk.UpdateLayout();list.UnselectAll();((ListBoxItem)list.Items[1]).IsSelected=true;
                Click(desk,"4 per side");Assert.Equal(4,((PrintBatchItem)((ListBoxItem)list.Items[1]).Tag).Options.PerSide);Assert.True(((PrintBatchItem)((ListBoxItem)list.Items[0]).Tag).Options.Booklet);
                Pump(()=>All<TextBlock>(desk).Any(t=>t.Text.StartsWith("Photo.png\nSide")));Snapshot(desk,"desk-groups");
                Fliquora.Desktop.UI.ThemeService.Apply("Dark");desk.UpdateLayout();Snapshot(desk,"desk-dark");Fliquora.Desktop.UI.ThemeService.Apply("Light");
                All<Expander>(desk).Single().IsExpanded=true;desk.UpdateLayout();All<ComboBox>(desk).Single(c=>c.Items.Contains("Three copies")).SelectedItem="Three copies";Click(desk,"Use preset");Assert.True(Button(desk,"Print all files").IsEnabled);Assert.Equal(3,((PrintBatchItem)((ListBoxItem)list.Items[1]).Tag).Options.Copies);
                All<Expander>(desk).Single().IsExpanded=false;desk.Width=940;desk.Height=620;desk.UpdateLayout();Snapshot(desk,"desk-compact");
                var print=Button(desk,"Print all files");Assert.True(print.TranslatePoint(new Point(),desk).Y+print.ActualHeight<desk.ActualHeight);
                list.UnselectAll();((ListBoxItem)list.Items[0]).IsSelected=true;Pump(()=>All<TextBlock>(desk).Any(t=>t.Text.StartsWith("Lecture.pdf\nSide")));Click(desk,"›");Pump(()=>All<TextBlock>(desk).Any(t=>t.Text.Contains("Side 2 of 4")));
            }
            finally { desk.Close(); Pump(() => !desk.IsVisible); }
        }
        finally { Directory.Delete(root, true); }
    }
    private sealed class ImmediateProgress(Action<string> report) : IProgress<string> { public void Report(string value) => report(value); }
    private static Button Button(Window window, string text) { window.UpdateLayout(); return All<Button>(window).Single(b => b.Content?.ToString() == text); }
    private static void Click(Window window, string text) { Button(window, text).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent)); window.UpdateLayout(); }
    private static void WaitTask(Task task) { Pump(() => task.IsCompleted, 45000); task.GetAwaiter().GetResult(); }
    private static void Pump(Func<bool> condition, int milliseconds = 15000)
    { var end = DateTime.UtcNow.AddMilliseconds(milliseconds); while (!condition()) { if (DateTime.UtcNow > end) throw new TimeoutException("Print desk check timed out."); var frame = new DispatcherFrame(); Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false)); Dispatcher.PushFrame(frame); Thread.Sleep(15); } }
    private static IEnumerable<T> All<T>(DependencyObject parent) where T : DependencyObject
    { for (int index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++) { var child = VisualTreeHelper.GetChild(parent, index); if (child is T match) yield return match; foreach (var nested in All<T>(child)) yield return nested; } }
    private static void Snapshot(Window window, string name)
    {
        string? directory = Environment.GetEnvironmentVariable("FLIQUORA_UI_QA_DIR"); if (string.IsNullOrEmpty(directory)) return; Directory.CreateDirectory(directory);
        var until = DateTime.UtcNow.AddMilliseconds(250); Pump(() => DateTime.UtcNow >= until); window.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight), 96, 96, PixelFormats.Pbgra32); bitmap.Render(window);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using var stream = File.Create(Path.Combine(directory, name + ".png")); encoder.Save(stream);
    }
}
