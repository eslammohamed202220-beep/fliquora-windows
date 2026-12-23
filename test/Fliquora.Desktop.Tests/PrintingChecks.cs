using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Fliquora.Desktop.Printing;
using Fliquora.Desktop.Views;
using ImageMagick;

namespace Fliquora.Desktop.Tests;

internal static class PrintingChecks
{
    public static void Run()
    {
        string root = Path.Combine(Path.GetTempPath(), "FliquoraPrinting_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            Mark("start");
            string first = Path.Combine(root, "red.png"), second = Path.Combine(root, "blue.png");
            using (var image = new MagickImage(MagickColors.Red, 600, 400)) image.Write(first);
            using (var image = new MagickImage(MagickColors.Blue, 400, 600)) image.Write(second);
            var hashes = new[] { first, second }.Select(path => SHA256.HashData(File.ReadAllBytes(path))).ToArray();
            var store = new PrintProfileStore(root); store.Remember(new() { Printer = "Example", Range = "2-3", Copies = 8, PerSide = 2, Reverse = true }, "Office");
            var loaded = new PrintProfileStore(root); Assert.Equal(2, loaded.Last.PerSide); Assert.Equal(1, loaded.Last.Copies); Assert.Equal("", loaded.Last.Range); Assert.False(loaded.Last.Reverse); Assert.Single(loaded.Presets);
            Assert.Equal(8, loaded.Presets["Office"].Copies); Assert.Equal("2-3", loaded.Presets["Office"].Range);
            string malformed = Path.Combine(root, "Malformed"); Directory.CreateDirectory(malformed); File.WriteAllText(Path.Combine(malformed, "printing.json"), "{\"Last\":{},\"Presets\":{\"Broken\":null}}"); Assert.NotNull(new PrintProfileStore(malformed).Error);
            var printers = PrintService.Printers(); Assert.NotEmpty(printers); Mark("printers");
            var wheel = new MainWindow(root, preview: true);
            try
            {
                wheel.Show(); wheel.BuildWheel(new[] { first, second });
                ((Button)wheel.FindName("BtnPrint")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); wheel.UpdateLayout();
                Assert.Equal(4, All<Button>(wheel).Count(button => System.Windows.Automation.AutomationProperties.GetName(button) is "Print PDFs and photos" or "Print in black and white" or "Print two pages per side" or "Print four pages per side"));
                Snapshot(wheel, "print-wheel");
            }
            finally { wheel.Close(); }
            Fliquora.Desktop.UI.ThemeService.Apply("Light");
            var window = new PrintWindow(new[] { first, second }, stateDirectory: root) { ShowActivated = false };
            try
            {
                window.Show(); Pump(() => All<Button>(window).Any(b => b.Content?.ToString() == "Print" && b.IsEnabled));
                var picker = All<ComboBox>(window).Single(c => c.ItemsSource is PrinterChoice[]); Assert.Equal(printers.Length, picker.Items.Count);
                if (picker.Items.Count > 1) { picker.SelectedIndex = 1; Pump(() => All<Button>(window).Any(b => b.Content?.ToString() == "Print" && b.IsEnabled)); Assert.Contains(((PrinterChoice)picker.SelectedItem).Name, string.Join(" ", All<TextBlock>(window).Select(t => t.Text))); }
                Assert.NotNull(All<System.Windows.Controls.Image>(window).Single().Source);
                Snapshot(window, "print-preview");
                Fliquora.Desktop.UI.ThemeService.Apply("Dark"); window.UpdateLayout(); Snapshot(window, "print-dark"); Fliquora.Desktop.UI.ThemeService.Apply("Light");
                var fields = All<TextBox>(window).Where(t => t.IsVisible).ToArray(); fields[0].Text = "0";
                Assert.False(All<Button>(window).Single(b => b.Content?.ToString() == "Print").IsEnabled);
                fields[0].Text = "1"; fields[1].Text = "5";
                Assert.False(All<Button>(window).Single(b => b.Content?.ToString() == "Print").IsEnabled);
                fields[1].Text = "1-2"; Pump(() => All<Button>(window).Any(b => b.Content?.ToString() == "Print" && b.IsEnabled));
                window.Height = 540; window.UpdateLayout(); Snapshot(window, "print-compact");
            }
            finally { window.Close(); } Mark("preview-closed");
            var pdfPrinter = printers.FirstOrDefault(p => p.Name == "Microsoft Print to PDF");
            if (pdfPrinter != null)
            {
                string output = Path.Combine(root, "printed.pdf");
                using var input = PrintInput.Open(new[] { first, second }, default);
                var paper = pdfPrinter.Papers.FirstOrDefault(p => p.Kind == System.Drawing.Printing.PaperKind.A4) ?? pdfPrinter.Papers.First();
                var options = new PrintOptions { Printer = pdfPrinter.Name, Paper = paper.PaperName, PerSide = 2, Grayscale = true };
                Mark("send-start"); var print = PrintService.SendAsync(input, options, null, default, output);
                Pump(() => print.IsCompleted, 30000); print.GetAwaiter().GetResult();
                Mark("send-done");
                Pump(() => File.Exists(output) && new FileInfo(output).Length > 100, 10000);
                using (var pdf = PdfSharp.Pdf.IO.PdfReader.Open(output, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import)) Assert.Equal(1, pdf.PageCount);
                using (var stream = File.OpenRead(output))
                using (var bitmap = PDFtoImage.Conversion.ToImage(stream, options: new(Dpi: 60)))
                {
                    Assert.True(bitmap.Width > 400); Assert.True(bitmap.Height > 500);
                    int nonWhite = 0;
                    for (int y = 0; y < bitmap.Height; y += 8) for (int x = 0; x < bitmap.Width; x += 8)
                    { var pixel = bitmap.GetPixel(x, y); if (pixel.Red < 240) { nonWhite++; Assert.InRange(Math.Abs(pixel.Red - pixel.Green), 0, 3); Assert.InRange(Math.Abs(pixel.Red - pixel.Blue), 0, 3); } }
                    Assert.True(nonWhite > 50, "Actual spooled output must contain both rendered grayscale photos.");
                }
                string? evidence = Environment.GetEnvironmentVariable("FLIQUORA_UI_QA_DIR"); if (!string.IsNullOrEmpty(evidence)) File.Copy(output, Path.Combine(evidence, "actual-spooled-print.pdf"), true);
                var cancelled = new CancellationTokenSource(); cancelled.Cancel();
                var cancellation = PrintService.SendAsync(input, options, null, cancelled.Token, Path.Combine(root, "cancelled.pdf"));
                Pump(() => cancellation.IsCompleted);
                Assert.ThrowsAny<OperationCanceledException>(() => cancellation.GetAwaiter().GetResult());
                Assert.False(File.Exists(Path.Combine(root, "cancelled.pdf")));
                string mixedOutput = Path.Combine(root, "mixed-printed.pdf");
                using var mixed = PrintInput.Open(new[] { output, first }, default); Assert.Equal(2, mixed.Pages.Count);
                var mixedOptions = options.Copy(); mixedOptions.PerSide = 1; mixedOptions.Range = "2,1"; mixedOptions.Copies = 2; mixedOptions.Landscape = true;
                var mixedPrint = PrintService.SendAsync(mixed, mixedOptions, null, default, mixedOutput); Pump(() => mixedPrint.IsCompleted, 30000); mixedPrint.GetAwaiter().GetResult();
                Pump(() => File.Exists(mixedOutput) && new FileInfo(mixedOutput).Length > 100, 10000);
                using var mixedPdf = PdfSharp.Pdf.IO.PdfReader.Open(mixedOutput, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
                Assert.Equal(4, mixedPdf.PageCount); Assert.True(mixedPdf.Pages[0].Width.Point > mixedPdf.Pages[0].Height.Point);
            }
            Assert.Equal(hashes[0], SHA256.HashData(File.ReadAllBytes(first))); Assert.Equal(hashes[1], SHA256.HashData(File.ReadAllBytes(second)));
            Mark("all-done");
        }
        finally { Directory.Delete(root, true); }
    }
    private static void Mark(string stage)
    { string? dir = Environment.GetEnvironmentVariable("FLIQUORA_UI_QA_DIR"); if (string.IsNullOrEmpty(dir)) return; Directory.CreateDirectory(dir); File.WriteAllText(Path.Combine(dir, "printing-stage.txt"), stage); }
    private static void Pump(Func<bool> condition, int timeout = 12000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeout);
        while (!condition()) { if (DateTime.UtcNow > deadline) throw new TimeoutException("Printing check timed out."); var frame = new DispatcherFrame(); Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false)); Dispatcher.PushFrame(frame); Thread.Sleep(20); }
    }
    private static IEnumerable<T> All<T>(DependencyObject parent) where T : DependencyObject
    { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) { var child = VisualTreeHelper.GetChild(parent, i); if (child is T item) yield return item; foreach (var nested in All<T>(child)) yield return nested; } }
    private static void Snapshot(Window window, string name)
    {
        string? dir = Environment.GetEnvironmentVariable("FLIQUORA_UI_QA_DIR"); if (string.IsNullOrEmpty(dir)) return; Directory.CreateDirectory(dir); window.UpdateLayout();
        var settle = DateTime.UtcNow.AddMilliseconds(220); Pump(() => DateTime.UtcNow >= settle);
        window.UpdateLayout();
        var image = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight), 96, 96, PixelFormats.Pbgra32); image.Render(window);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image)); using var stream = File.Create(Path.Combine(dir, name + ".png")); encoder.Save(stream);
    }
}
