using System.IO;
using System.IO.Compression;
using System.Xml.Linq;
using Fliquora.Core.Models;
using Fliquora.Core.Services;
using UglyToad.PdfPig.Writer;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Core;

namespace Fliquora.Tests;

public sealed class DocumentConversionTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "FliquoraDocuments_" + Guid.NewGuid().ToString("N"));
    public DocumentConversionTests() => Directory.CreateDirectory(_root);
    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, true); }
    private string Pdf()
    {
        var builder = new PdfDocumentBuilder(); var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        builder.AddPage(595,842).AddText("Invoice <sample> & customer", 14, new PdfPoint(50,750), font);
        builder.AddPage(595,842).AddText("Second page total 125.50", 12, new PdfPoint(50,750), font);
        string path = Path.Combine(_root,"invoice.pdf"); File.WriteAllBytes(path,builder.Build()); return path;
    }
    [Theory][InlineData("docx")][InlineData("html")][InlineData("rtf")]
    public async Task Pdf_Converts_Editable_Content_And_Preserves_Original(string format)
    {
        string source=Pdf(); byte[] original=File.ReadAllBytes(source);
        Assert.Contains(FliquoraCatalog.GetTargets(new[]{source},WheelType.Conversions),t=>t.Id==format);
        var job=Assert.Single(await new JobQueueService().EnqueueBatchAsync(new[]{source},new(format,format,format)));
        Assert.Equal(JobStatus.Completed,job.Status); Assert.Equal(original,File.ReadAllBytes(source));
        if(format=="docx") { using var zip=ZipFile.OpenRead(job.OutputPath); var document=XDocument.Load(zip.GetEntry("word/document.xml")!.Open()); Assert.Contains("Invoice <sample> & customer",document.Root!.Value); Assert.Contains("Second page",document.Root!.Value); Assert.NotNull(zip.GetEntry("[Content_Types].xml")); }
        else { string text=File.ReadAllText(job.OutputPath); Assert.Contains("Invoice",text); if(format=="html") {Assert.Contains("&lt;sample&gt;",text);Assert.DoesNotContain("<sample>",text);} else Assert.StartsWith("{\\rtf1",text); }
        var again=Assert.Single(await new JobQueueService().EnqueueBatchAsync(new[]{source},new(format,format,format))); Assert.Equal(JobStatus.Completed,again.Status); Assert.NotEqual(job.OutputPath,again.OutputPath);
    }
    [Theory][InlineData("webp")][InlineData("tiff")]
    public async Task Pdf_Exports_Additional_Real_Page_Images(string format)
    {
        var job=Assert.Single(await new JobQueueService().EnqueueBatchAsync(new[]{Pdf()},new(format,format,format))); Assert.Equal(JobStatus.Completed,job.Status);
        Assert.Equal(2,Directory.GetFiles(job.OutputPath).Length); foreach(var path in Directory.GetFiles(job.OutputPath)) {using var image=new ImageMagick.MagickImage(path);Assert.Equal(format,image.Format.ToString().ToLowerInvariant());}
    }
    [Fact]
    public async Task Corrupt_Pdf_Fails_Without_Publishing_A_Partial_Document()
    {
        string source=Path.Combine(_root,"broken.pdf");File.WriteAllText(source,"%PDF-1.7 broken");
        var job=Assert.Single(await new JobQueueService().EnqueueBatchAsync(new[]{source},new("docx","WORD","Word"))); Assert.Equal(JobStatus.Failed,job.Status); Assert.NotEmpty(job.ErrorMessage); Assert.Single(Directory.GetFiles(_root));
    }
    [Fact]
    public async Task Word_To_Pdf_Works_Offline_And_Preserves_Page_Breaks()
    {
        string source=Pdf();var queue=new JobQueueService();var word=Assert.Single(await queue.EnqueueBatchAsync(new[]{source},new("docx","WORD","Word")));Assert.Equal(JobStatus.Completed,word.Status);byte[] original=File.ReadAllBytes(word.OutputPath);
        Assert.Contains(FliquoraCatalog.GetTargets(new[]{word.OutputPath},WheelType.Conversions),t=>t.Id=="wordPDF");
        var pdf=Assert.Single(await queue.EnqueueBatchAsync(new[]{word.OutputPath},new("wordPDF","PDF","PDF")));Assert.True(pdf.Status==JobStatus.Completed,pdf.ErrorMessage);Assert.Equal(original,File.ReadAllBytes(word.OutputPath));Assert.NotEqual(source,pdf.OutputPath);
        using var result=PdfSharp.Pdf.IO.PdfReader.Open(pdf.OutputPath,PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);Assert.Equal(2,result.PageCount);
    }
    [Fact]
    public async Task Scanned_Pdf_Produces_Editable_Word_With_Local_Ocr()
    {
        string photo=Path.Combine(_root,"scan.png");using(var image=new ImageMagick.MagickImage(ImageMagick.MagickColors.White,1400,500)) {new ImageMagick.Drawing.Drawables().Font("Arial").FontPointSize(70).FillColor(ImageMagick.MagickColors.Black).Text(70,160,"FLIQUORA INVOICE").Text(70,280,"TOTAL 125").Draw(image);image.Write(photo);}
        var queue=new JobQueueService();var source=Assert.Single(await queue.EnqueueBatchAsync(new[]{photo},new("pdf","PDF","PDF")));Assert.Equal(JobStatus.Completed,source.Status);
        var result=Assert.Single(await queue.EnqueueBatchAsync(new[]{source.OutputPath},new("docx","WORD","Word"){OcrLanguage="eng"}));Assert.True(result.Status==JobStatus.Completed,result.ErrorMessage);Assert.Contains("OCR",result.WarningMessage);
        using var zip=ZipFile.OpenRead(result.OutputPath);using var stream=zip.GetEntry("word/document.xml")!.Open();Assert.Contains("INVOICE",XDocument.Load(stream).Root!.Value);
    }
    [Fact]
    public async Task Huge_Page_Export_Fails_Clearly_Before_Allocating_A_Large_Bitmap()
    {
        string source=Path.Combine(_root,"large.pdf");using(var document=new PdfSharp.Pdf.PdfDocument()){var page=document.AddPage();page.Width=PdfSharp.Drawing.XUnit.FromPoint(10000);page.Height=PdfSharp.Drawing.XUnit.FromPoint(10000);document.Save(source);}
        var result=Assert.Single(await new JobQueueService().EnqueueBatchAsync(new[]{source},new("png","PNG","PNG")));Assert.Equal(JobStatus.Failed,result.Status);Assert.Contains("40-megapixel",result.ErrorMessage);Assert.Empty(Directory.GetDirectories(_root));
    }
    [Fact]
    public async Task Precancelled_Document_Export_Does_Not_Create_Output()
    {
        string source=Pdf();using var cancellation=new CancellationTokenSource();cancellation.Cancel();await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>new Fliquora.Core.Converters.PdfDocumentConverter().ExecuteAsync(new(){SourceFilePath=source,Target=new("docx","WORD","Word")},cancellation.Token,null));Assert.Single(Directory.GetFiles(_root));
    }
    [Fact]
    public async Task Arabic_Word_Body_And_Table_Render_To_A_Real_Pdf()
    {
        var queue=new JobQueueService();var word=Assert.Single(await queue.EnqueueBatchAsync(new[]{Pdf()},new("docx","WORD","Word")));
        using(var zip=ZipFile.Open(word.OutputPath,ZipArchiveMode.Update))
        {
            XDocument document;using(var input=zip.GetEntry("word/document.xml")!.Open())document=XDocument.Load(input);XNamespace w=document.Root!.Name.Namespace;
            document.Descendants(w+"t").First().Value="فاتورة العميل — مرحباً بكم";
            var body=document.Root.Element(w+"body")!;body.Element(w+"sectPr")!.AddBeforeSelf(new XElement(w+"tbl",new XElement(w+"tr",new XElement(w+"tc",new XElement(w+"p",new XElement(w+"r",new XElement(w+"t","الإجمالي")))),new XElement(w+"tc",new XElement(w+"p",new XElement(w+"r",new XElement(w+"t","125.50")))))));
            zip.GetEntry("word/document.xml")!.Delete();using var output=zip.CreateEntry("word/document.xml").Open();document.Save(output);
        }
        var result=Assert.Single(await queue.EnqueueBatchAsync(new[]{word.OutputPath},new("wordPDF","PDF","PDF")));Assert.True(result.Status==JobStatus.Completed,result.ErrorMessage);
        using var pdf=File.OpenRead(result.OutputPath);using var bitmap=PDFtoImage.Conversion.ToImage(pdf,page:0,options:new(Dpi:96));Assert.True(bitmap.Width>500);
        string? qa=Environment.GetEnvironmentVariable("FLIQUORA_QA_DIR");if(!string.IsNullOrEmpty(qa)){Directory.CreateDirectory(qa);using var data=bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png,100);File.WriteAllBytes(Path.Combine(qa,"arabic-word-pdf.png"),data.ToArray());File.Copy(result.OutputPath,Path.Combine(qa,"arabic-word.pdf"),true);File.Copy(word.OutputPath,Path.Combine(qa,"arabic-word.docx"),true);}
    }
}
