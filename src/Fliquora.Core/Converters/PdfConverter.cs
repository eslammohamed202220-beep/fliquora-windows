using System.IO;
using System.Text;
using ImageMagick;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using Fliquora.Core.Models;
using Fliquora.Core.Services;

namespace Fliquora.Core.Converters;

public sealed class PdfConverter : IFileConverter
{
    public static bool IsCombined(IReadOnlyList<string> files, WheelTarget target) =>
        files.Count > 1 && ((target.Id is "pdf" or "createPDF" && files.All(FliquoraCatalog.IsSupportedImage)) ||
        (target.Id == "mergePDF" && files.All(IsPdf)) || (target.Id=="scanPDF"&&files.All(f=>IsPdf(f)||FliquoraCatalog.IsSupportedImage(f))));

    public static bool IsPdf(string path) => Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase);

    public bool CanHandle(string path, WheelTarget target) =>
        (FliquoraCatalog.IsSupportedImage(path) && target.Id is "pdf" or "createPDF" or "scanPDF") ||
        (IsPdf(path) && (target.IsTool ? target.Id is "mergePDF" or "splitPDF" or "rotatePDF" or "reversePDF" or "pagesPDF" or "metadata" or "compress" or "cropPDF" or "scanPDF"
            : target.Id is "png" or "jpg" or "webp" or "tiff" or "txt" or "md"));

    public Task<ConversionResult> ExecuteAsync(ConversionJob job, CancellationToken ct, IProgress<double>? progress) => Task.Run(async () =>
    {
        string? output = null;
        using var transaction = new GeneratedOutput();
        try
        {
            ct.ThrowIfCancellationRequested();
            if (!CanHandle(job.SourceFilePath, job.Target)) throw new NotSupportedException("Unsupported PDF operation.");
            var files = job.SourceFilePaths.Count > 0 ? job.SourceFilePaths : new[] { job.SourceFilePath };
            string dir = job.OutputDirectory ?? Path.GetDirectoryName(job.SourceFilePath)!;
            string name = Path.GetFileNameWithoutExtension(job.SourceFilePath);
            string id = job.Target.Id;
            string message = "PDF operation complete.";
            progress?.Report(0.02);

            if(id=="scanPDF")
            {
                output=transaction.File(dir,name+" Scanned","pdf");using var document=new PdfDocument();
                using var reservation = job.Target.ScanOcr ? await OcrService.ReserveAsync(ct) : null;
                int pageCount = 0;
                using (var ocr = job.Target.ScanOcr ? new OcrService.Document(output, job.Target.OcrLanguage) : null)
                {
                void Append(MagickImage image, double width, double height)
                {
                    ct.ThrowIfCancellationRequested();
                    double scale = width / image.Width;
                    if (++pageCount > 500) throw new InvalidDataException("Scanning supports up to 500 pages per job.");
                    DocumentScan.Apply(image, job.Target); ct.ThrowIfCancellationRequested();
                    if (ocr != null) ocr.AddPage(image, ct);
                    else AddImage(document, image.ToByteArray(MagickFormat.Png24), image.Width * scale, image.Height * scale);
                }
                for(int fileIndex=0;fileIndex<files.Count;fileIndex++)
                {
                    ct.ThrowIfCancellationRequested();string file=files[fileIndex];
                    if(IsPdf(file))
                    {
                        using var source=PdfReader.Open(file,PdfDocumentOpenMode.Import);using var stream=File.OpenRead(file);
                        if(pageCount+source.PageCount>500)throw new InvalidDataException("Scanning supports up to 500 pages per job.");
                        for(int index=0;index<source.PageCount;index++)
                        {
                            ct.ThrowIfCancellationRequested();
                            var page=source.Pages[index];
                            if(page.Width.Point*page.Height.Point*200*200/72/72>40_000_000)throw new InvalidDataException("A scan page exceeds the 40-megapixel render limit.");
                            using var bitmap=PDFtoImage.Conversion.ToImage(stream,page:index,leaveOpen:true,options:new(Dpi:200));
                            using var data=bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png,100);using var image=new MagickImage(data.ToArray());
                            Append(image,image.Width*72d/200,image.Height*72d/200);
                            progress?.Report(.9*(fileIndex+(index+1d)/source.PageCount)/files.Count);
                        }
                    }
                    else
                    {
                        using var image=ImageConverter.ReadImage(file);Append(image,image.Width*.75,image.Height*.75);
                    }
                    progress?.Report(.9*(fileIndex+1)/files.Count);
                }
                if (ocr == null) SaveNew(document,output,ct);
                else message = ocr.PagesWithText > 0 ? $"Searchable PDF · text detected on {ocr.PagesWithText}/{pageCount} pages. Review OCR; recognition may contain mistakes." : "Scanned PDF created, but no text was recognized. Try another language, clearer pages or grayscale mode.";
                }
            }
            else if (id is "pdf" or "createPDF")
            {
                output = transaction.File(dir, files.Count > 1 ? name + " Combined" : name, "pdf");
                using var document = new PdfDocument();
                for (int i = 0; i < files.Count; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    using var image = ImageConverter.ReadImage(files[i]);
                    image.AutoOrient();
                    image.BackgroundColor = MagickColors.White;
                    image.ColorAlpha(MagickColors.White);
                    image.HasAlpha = false;
                    AddImage(document, image.ToByteArray(MagickFormat.Jpeg), image.Width * 0.75, image.Height * 0.75);
                    progress?.Report(0.9 * (i + 1) / files.Count);
                }
                SaveNew(document, output, ct);
            }
            else if (id is "png" or "jpg" or "webp" or "tiff")
            {
                output = transaction.Folder(dir, name + " Pages");
                using var pdf = PdfReader.Open(job.SourceFilePath, PdfDocumentOpenMode.Import);
                if(pdf.PageCount is < 1 or > 1000) throw new InvalidDataException("Page image export supports 1–1,000 pages.");
                using var stream = File.OpenRead(job.SourceFilePath);
                for (int i = 0; i < pdf.PageCount; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    ValidateRenderPage(pdf.Pages[i].Width.Point,pdf.Pages[i].Height.Point,150);
                    using var bitmap = PDFtoImage.Conversion.ToImage(stream, page: i, leaveOpen: true, options: new(Dpi: 150));
                    if(id is "webp" or "tiff")
                    {
                        using var png=bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png,100);using var image=new MagickImage(png.ToArray());
                        image.Write(Path.Combine(output,$"Page {i+1:D4}.{id}"),id=="webp"?MagickFormat.WebP:MagickFormat.Tiff);
                        progress?.Report((double)(i+1)/pdf.PageCount);continue;
                    }
                    using var data = bitmap.Encode(id == "png" ? SkiaSharp.SKEncodedImageFormat.Png : SkiaSharp.SKEncodedImageFormat.Jpeg, 90);
                    using var file = new FileStream(Path.Combine(output, $"Page {i + 1:D4}.{id}"), FileMode.CreateNew);
                    data.SaveTo(file);
                    progress?.Report((double)(i + 1) / pdf.PageCount);
                }
            }
            else if (id is "txt" or "md")
            {
                using var pdf = UglyToad.PdfPig.PdfDocument.Open(job.SourceFilePath);
                if(pdf.NumberOfPages>1000)throw new InvalidDataException("Text export supports up to 1,000 PDF pages.");
                var text = new StringBuilder();
                foreach (var page in pdf.GetPages())
                {
                    ct.ThrowIfCancellationRequested();
                    if (id == "md") text.AppendLine($"## Page {page.Number}\n");
                    text.AppendLine(ContentOrderTextExtractor.GetText(page)).AppendLine();
                    if(text.Length>10_000_000)throw new InvalidDataException("Text export exceeds the 10-million-character limit.");
                    progress?.Report((double)page.Number / pdf.NumberOfPages);
                }
                if (string.IsNullOrWhiteSpace(text.ToString()) || !pdf.GetPages().Any(p => p.Letters.Count > 0))
                    throw new InvalidOperationException("This PDF has no selectable text. Scanned pages require OCR; use PNG/JPG export instead.");
                output = transaction.File(dir, name, id);
                using var file = new FileStream(output, FileMode.CreateNew);
                using var writer = new StreamWriter(file, new UTF8Encoding(false));
                writer.Write(text.ToString());
            }
            else if (id == "splitPDF")
            {
                output = transaction.Folder(dir, name + " Split");
                using var source = PdfReader.Open(job.SourceFilePath, PdfDocumentOpenMode.Import);
                for (int i = 0; i < source.PageCount; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    using var pagePdf = new PdfDocument();
                    pagePdf.AddPage(source.Pages[i]);
                    SaveNew(pagePdf, Path.Combine(output, $"Page {i + 1:D4}.pdf"), ct);
                    progress?.Report((double)(i + 1) / source.PageCount);
                }
            }
            else if (id == "compress")
            {
                output = transaction.File(dir, name + " Compressed", "pdf");
                using var source = PdfReader.Open(job.SourceFilePath, PdfDocumentOpenMode.Import);
                using var stream = File.OpenRead(job.SourceFilePath);
                using var document = new PdfDocument();
                for (int i = 0; i < source.PageCount; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    ValidateRenderPage(source.Pages[i].Width.Point,source.Pages[i].Height.Point,120);
                    using var bitmap = PDFtoImage.Conversion.ToImage(stream, page: i, leaveOpen: true, options: new(Dpi: 120));
                    using var data = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 65);
                    AddImage(document, data.ToArray(), bitmap.Width * 72.0 / 120, bitmap.Height * 72.0 / 120);
                    progress?.Report(0.9 * (i + 1) / source.PageCount);
                }
                SaveNew(document, output, ct);
            }
            else
            {
                output = transaction.File(dir, name + " " + id.Replace("PDF", ""), "pdf");
                using var document = new PdfDocument();
                foreach (string path in files)
                {
                    ct.ThrowIfCancellationRequested();
                    using var source = PdfReader.Open(path, PdfDocumentOpenMode.Import);
                    var pages = id == "pagesPDF" ? ParsePages(job.Target.PageSelection, source.PageCount) :
                        id == "reversePDF" ? Enumerable.Range(0, source.PageCount).Reverse().ToArray() : Enumerable.Range(0, source.PageCount).ToArray();
                    foreach (int index in pages)
                    {
                        ct.ThrowIfCancellationRequested();
                        var page = document.AddPage(source.Pages[index]);
                        if (id == "rotatePDF") page.Rotate = (page.Rotate + 90) % 360;
                        if (id == "cropPDF") DocumentScan.CropPage(page,job.Target);
                    }
                }
                // Import into a fresh document: source document information/XMP is not copied.
                SaveNew(document, output, ct);
            }
            ct.ThrowIfCancellationRequested();
            output = transaction.Commit(ct);
            progress?.Report(1);
            return new ConversionResult { Success = true, OutputPath = output!, Message = message };
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { return new ConversionResult { Message = "PDF: " + ex.Message }; }
    }, ct);

    public static int[] ParsePages(string selection, int count)
    {
        var pages = new List<int>();
        foreach (string part in selection.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var range = part.Split('-', StringSplitOptions.TrimEntries);
            if (range.Length > 2 || !int.TryParse(range[0], out int start) || start < 1 || start > count)
                throw new ArgumentException("Enter page numbers in range, for example: 1,3-5,2.");
            int end = start;
            if (range.Length == 2 && (!int.TryParse(range[1], out end) || end < start || end > count))
                throw new ArgumentException("Invalid page range.");
            pages.AddRange(Enumerable.Range(start - 1, end - start + 1));
        }
        if (pages.Count == 0) throw new ArgumentException("Select at least one page.");
        return pages.ToArray();
    }

    internal static void ValidateRenderPage(double width,double height,int dpi)
    {
        double pixels=width*height*dpi*dpi/72/72;
        if(!double.IsFinite(pixels)||width<=0||height<=0||pixels>40_000_000) throw new InvalidDataException("A PDF page exceeds the safe 40-megapixel rendering limit.");
    }

    private static void AddImage(PdfDocument document, byte[] bytes, double width, double height)
    {
        using var stream = new MemoryStream(bytes);
        using var image = XImage.FromStream(stream);
        var page = document.AddPage();
        page.Width = XUnit.FromPoint(Math.Max(1, width));
        page.Height = XUnit.FromPoint(Math.Max(1, height));
        using var graphics = XGraphics.FromPdfPage(page);
        graphics.DrawImage(image, 0, 0, width, height);
    }

    private static void SaveNew(PdfDocument document, string output, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var stream = new FileStream(output, FileMode.CreateNew);
        document.Save(stream, false);
    }

}
