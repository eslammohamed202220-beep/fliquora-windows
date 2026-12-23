using System.IO;
using System.Drawing;
using System.Drawing.Printing;
using System.Drawing.Drawing2D;
using Fliquora.Core.Converters;
using Fliquora.Core.Services;
using ImageMagick;
using ImageConverter = Fliquora.Core.Converters.ImageConverter;

namespace Fliquora.Desktop.Printing;

public sealed record PrinterChoice(string Name, bool Default, bool Duplex, bool Color, PaperSize[] Papers)
{
    public override string ToString() => Name + (Default ? " (default)" : "");
}
public sealed class PrintOptions
{
    public string Printer { get; set; } = "";
    public string Paper { get; set; } = "";
    public bool Landscape { get; set; }
    public bool Grayscale { get; set; }
    public string Sides { get; set; } = "One-sided";
    public int Copies { get; set; } = 1;
    public int PerSide { get; set; } = 1;
    public string Range { get; set; } = "";
    public string Subset { get; set; } = "All pages";
    public bool Reverse { get; set; }
    public bool ActualSize { get; set; }
    public int Dpi { get; set; } = 200;
    public bool Booklet { get; set; }
    public bool NumberPages { get; set; }
    public bool RightBinding { get; set; }
    public string DocumentLabel { get; set; } = "";
    public PrintOptions Copy() => (PrintOptions)MemberwiseClone();
}

/// <summary>Read locks preserve the selected originals throughout preview and spooling.</summary>
public sealed class PrintInput : IDisposable
{
    private readonly List<FileStream> _locks = new();
    public List<(string Path, int Page, double Width, double Height)> Pages { get; } = new();
    public int FileCount { get; private set; }
    public static PrintInput Open(IEnumerable<string> paths, CancellationToken ct)
    {
        var input = new PrintInput();
        try
        {
            foreach (string path in paths)
            {
                ct.ThrowIfCancellationRequested();
                if (!PrintPlan.Supports(path)) throw new NotSupportedException("Print accepts PDFs and supported photos. Convert Office documents to PDF first.");
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException("Choose actual files instead of linked files.");
                input._locks.Add(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read));
                input.FileCount++;
                if (PdfConverter.IsPdf(path))
                {
                    using var pdf = PdfSharp.Pdf.IO.PdfReader.Open(path, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
                    if (!pdf.SecuritySettings.PermitPrint) throw new InvalidDataException("This PDF does not permit printing.");
                    int pageIndex = 0;
                    foreach (var page in pdf.Pages)
                    {
                        bool rotated = Math.Abs(page.Rotate) % 180 == 90;
                        input.Pages.Add((path, pageIndex++, (rotated ? page.Height.Point : page.Width.Point) / 72 * 100, (rotated ? page.Width.Point : page.Height.Point) / 72 * 100));
                    }
                }
                else
                {
                    using var image = ImageConverter.ReadImage(path); image.AutoOrient();
                    double dx = image.Density.X is >= 36 and <= 1200 ? image.Density.X : 96;
                    double dy = image.Density.Y is >= 36 and <= 1200 ? image.Density.Y : 96;
                    if (image.Density.Units == DensityUnit.PixelsPerCentimeter) { dx *= 2.54; dy *= 2.54; }
                    input.Pages.Add((path, -1, image.Width / dx * 100, image.Height / dy * 100));
                }
                if (input.Pages.Count > 1000 || input.FileCount > 200) throw new ArgumentException("Choose up to 200 files and 1,000 pages per print batch.");
            }
            if (input.Pages.Count == 0) throw new ArgumentException("Choose at least one PDF or photo with printable pages.");
            return input;
        }
        catch { input.Dispose(); throw; }
    }
    public Bitmap Render(int pageNumber, int dpi, bool gray, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested(); var page = Pages[pageNumber];
        int safeDpi = Math.Min(dpi, (int)Math.Sqrt(40_000_000d / Math.Max(1, page.Width * page.Height / 10000)));
        if (safeDpi < 36) throw new InvalidDataException("This page is too large to render safely.");
        byte[] png;
        if (page.Page >= 0)
        {
            using var stream = File.OpenRead(page.Path);
            using var bitmap = PDFtoImage.Conversion.ToImage(stream, page: page.Page, options: new(Dpi: safeDpi));
            using var data = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100); png = data.ToArray();
        }
        else
        {
            using var image = ImageConverter.ReadImage(page.Path); image.AutoOrient();
            image.Resize(new MagickGeometry((uint)Math.Max(1, page.Width / 100 * safeDpi), (uint)Math.Max(1, page.Height / 100 * safeDpi)) { Greater = true });
            png = image.ToByteArray(MagickFormat.Png);
        }
        ct.ThrowIfCancellationRequested();
        using var memory = new MemoryStream(png); using var decoded = new Bitmap(memory); var result = new Bitmap(decoded);
        if (!gray) return result;
        var output = new Bitmap(result.Width, result.Height);
        using (var graphics = Graphics.FromImage(output))
        using (var attributes = new System.Drawing.Imaging.ImageAttributes())
        {
            attributes.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix(new[] {
                new float[] {.299f,.299f,.299f,0,0}, new float[] {.587f,.587f,.587f,0,0}, new float[] {.114f,.114f,.114f,0,0}, new float[] {0,0,0,1,0}, new float[] {0,0,0,0,1} }));
            graphics.DrawImage(result, new Rectangle(0, 0, output.Width, output.Height), 0, 0, result.Width, result.Height, GraphicsUnit.Pixel, attributes);
        }
        result.Dispose(); return output;
    }
    public void Dispose() { foreach (var stream in _locks) stream.Dispose(); _locks.Clear(); }
}

public static class PrintService
{
    public static PrinterChoice[] Printers()
    {
        var choices = new List<PrinterChoice>();
        foreach (string name in PrinterSettings.InstalledPrinters)
        {
            try
            {
                var settings = new PrinterSettings { PrinterName = name }; if (!settings.IsValid) continue;
                choices.Add(new(name, settings.IsDefaultPrinter, settings.CanDuplex, settings.SupportsColor, settings.PaperSizes.Cast<PaperSize>().ToArray()));
            }
            catch (System.ComponentModel.Win32Exception) { }
        }
        return choices.OrderByDescending(c => c.Default).ThenBy(c => c.Name).ToArray();
    }
    public static void DrawSide(Graphics graphics, PrintInput input, int[] pages, RectangleF area, PrintOptions options, CancellationToken ct)
    {
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.CompositingQuality = CompositingQuality.HighQuality;
        int columns = options.PerSide == 1 ? 1 : 2, rows = options.PerSide == 4 ? 2 : 1;
        float gap = options.PerSide == 1 ? 0 : 12;
        for (int i = 0; i < pages.Length; i++)
        {
            if (pages[i] < 0) continue; // A booklet's padded page is deliberately blank.
            ct.ThrowIfCancellationRequested(); var page = input.Pages[pages[i]];
            double width = (area.Width - gap * (columns - 1)) / columns, height = (area.Height - gap * (rows - 1)) / rows;
            double left = area.X + (i % columns) * (width + gap), top = area.Y + (i / columns) * (height + gap);
            var fit = PrintPlan.Fit(page.Width, page.Height, left, top, width, height - (options.NumberPages ? 20 : 0), options.ActualSize);
            using var bitmap = input.Render(pages[i], options.Dpi, options.Grayscale, ct);
            graphics.DrawImage(bitmap, new RectangleF((float)fit.X, (float)fit.Y, (float)fit.Width, (float)fit.Height));
            if (options.NumberPages)
            {
                using var font = new Font("Segoe UI", 8, GraphicsUnit.Point);
                using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                string label = string.IsNullOrWhiteSpace(options.DocumentLabel) ? Path.GetFileName(page.Path) : options.DocumentLabel;
                if (label.Length > 45) label = label[..42] + "…";
                graphics.DrawString($"{label}  ·  {pages[i] + 1}/{input.Pages.Count}", font, Brushes.Black, new RectangleF((float)left, (float)(top + height - 19), (float)width, 18), format);
            }
        }
    }
    public static int[][] PlanSides(PrintInput input, PrintOptions options)
    {
        var pages = PrintPlan.Pages(options.Range, input.Pages.Count, options.Subset, options.Reverse);
        return options.Booklet ? PrintPlan.Booklet(pages, options.RightBinding) : PrintPlan.Sides(pages, options.PerSide);
    }
    public static int[][] Validate(PrintInput input, PrintOptions options, PrinterChoice printer)
    {
        if (options.Copies is < 1 or > 99) throw new ArgumentException("Choose 1–99 copies.");
        if (options.Dpi is < 36 or > 600) throw new ArgumentException("Choose a print resolution between 36 and 600 DPI.");
        if (options.Sides is not ("One-sided" or "Two-sided · long edge" or "Two-sided · short edge")) throw new ArgumentException("Choose a valid sides setting.");
        if (options.Sides != "One-sided" && !printer.Duplex) throw new ArgumentException("This printer does not support automatic two-sided printing.");
        if (options.Booklet && (!options.Landscape || options.PerSide != 2)) throw new ArgumentException("Booklets use landscape paper and two pages per side.");
        if (printer.Papers.All(p => p.PaperName != options.Paper)) throw new ArgumentException("Choose a supported paper size.");
        var sides = PlanSides(input, options);
        if (OutputSides(sides.Length, options) > 5000) throw new ArgumentException("Limit this job to 5,000 printed sides.");
        return sides;
    }
    public static int OutputSides(int sides, PrintOptions options) => (sides + (options.Sides != "One-sided" && sides % 2 == 1 && options.Copies > 1 ? 1 : 0)) * options.Copies;
    public static Task SendAsync(PrintInput input, PrintOptions options, IProgress<string>? progress, CancellationToken ct, string? pdfOutput = null) => Task.Run(() =>
    {
        var printer = Printers().FirstOrDefault(p => p.Name == options.Printer) ?? throw new IOException("This printer is no longer available. Refresh the printer list and choose another.");
        var sides = Validate(input, options, printer);
        using var document = new PrintDocument { DocumentName = "Fliquora — " + input.FileCount + " file(s)", PrintController = new StandardPrintController() };
        document.PrinterSettings.PrinterName = options.Printer;
        document.PrinterSettings.Copies = 1; // Software collation keeps driver copy limits predictable.
        if (printer.Duplex) document.PrinterSettings.Duplex = options.Sides switch { "Two-sided · long edge" => Duplex.Vertical, "Two-sided · short edge" => Duplex.Horizontal, _ => Duplex.Simplex };
        using var pdfDestination = pdfOutput == null ? null : new PdfDestination(pdfOutput);
        if (pdfOutput != null)
        {
            if (printer.Name != "Microsoft Print to PDF") throw new ArgumentException("A file destination is only supported for Microsoft Print to PDF.");
            if (File.Exists(pdfOutput)) throw new IOException("Choose a new PDF filename; existing files are never overwritten.");
            document.PrinterSettings.PrintToFile = true; document.PrinterSettings.PrintFileName = pdfDestination!.Staging;
        }
        var paper = printer.Papers.FirstOrDefault(p => p.PaperName == options.Paper) ?? throw new ArgumentException("Choose a paper size supported by this printer.");
        document.DefaultPageSettings.PaperSize = paper;
        document.DefaultPageSettings.Landscape = options.Landscape;
        document.DefaultPageSettings.Color = !options.Grayscale && printer.Color;
        document.DefaultPageSettings.Margins = new Margins(20, 20, 20, 20);
        int side = 0, copy = 0;
        // Pad an odd-sided duplex copy so the next copy starts on a fresh sheet.
        int perCopy = sides.Length + (options.Sides != "One-sided" && sides.Length % 2 == 1 && options.Copies > 1 ? 1 : 0);
        document.PrintPage += (_, e) =>
        {
            if (ct.IsCancellationRequested) { e.Cancel = true; return; }
            var settings = e.PageSettings;
            e.Graphics!.TranslateTransform(-settings.HardMarginX, -settings.HardMarginY);
            var printable = settings.PrintableArea;
            var area = RectangleF.Intersect(printable, new RectangleF(e.MarginBounds.X, e.MarginBounds.Y, e.MarginBounds.Width, e.MarginBounds.Height));
            if (side < sides.Length) DrawSide(e.Graphics, input, sides[side], area, options, ct);
            progress?.Report($"Sending copy {copy + 1}/{options.Copies} · side {Math.Min(side + 1, sides.Length)}/{sides.Length}");
            side++;
            if (side >= perCopy) { copy++; side = 0; }
            e.HasMorePages = copy < options.Copies;
        };
        ct.ThrowIfCancellationRequested(); document.Print(); ct.ThrowIfCancellationRequested(); pdfDestination?.Commit(ct);
    }, ct);
    private sealed class PdfDestination : IDisposable
    {
        private readonly string _destination;
        public string Staging { get; }
        public PdfDestination(string destination)
        {
            _destination = Path.GetFullPath(destination);
            if (File.Exists(_destination) || Directory.Exists(_destination)) throw new IOException("Choose a new output filename. Existing files are preserved.");
            Staging = Path.Combine(Path.GetDirectoryName(_destination)!, ".fliquora-print-" + Guid.NewGuid().ToString("N") + ".pdf");
        }
        public void Commit(CancellationToken ct)
        {
            for (int attempt = 0; ; attempt++)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    using (var complete = new FileStream(Staging, FileMode.Open, FileAccess.Read, FileShare.None))
                        if (complete.Length < 100) throw new IOException("The PDF printer produced an empty document.");
                    File.Move(Staging, _destination, false); return;
                }
                catch (IOException ex) when (attempt < 50 && !File.Exists(_destination) && (ex.HResult & 0xffff) is 2 or 32 or 33)
                { ct.WaitHandle.WaitOne(100); }
            }
        }
        public void Dispose() { try { File.Delete(Staging); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }
}
