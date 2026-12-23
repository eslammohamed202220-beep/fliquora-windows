using System.IO;
using ImageMagick;
using ImageMagick.Drawing;
using PdfSharp.Pdf.IO;
using Fliquora.Core.Converters;
using Fliquora.Core.Models;
using Fliquora.Core.Services;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace Fliquora.Tests;

public sealed class PdfWorkflowTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "FliquoraPdfTests_" + Guid.NewGuid().ToString("N"));
    public PdfWorkflowTests() => Directory.CreateDirectory(_dir);
    public void Dispose()
    {
        // Windows media/indexing handlers may briefly hold a fixture after decoding finishes.
        for (int attempt = 0; ; attempt++)
        {
            try { Directory.Delete(_dir, true); return; }
            catch (IOException ex) when ((ex.HResult & 0xffff) is 32 or 33 && attempt < 20) { Thread.Sleep(100); }
        }
    }

    private string Image(string name, uint width, uint height, MagickColor color)
    {
        string path = Path.Combine(_dir, name);
        using var image = new MagickImage(color, width, height);
        image.Write(path);
        return path;
    }

    private async Task<string> Combined(string id = "pdf")
    {
        var files = new[] { Image("first.png", 320, 160, MagickColors.Orange), Image("second.png", 160, 320, MagickColors.DodgerBlue) };
        var jobs = await new JobQueueService().EnqueueBatchAsync(files, new WheelTarget(id, "PDF", "PDF", isTool: id == "createPDF"));
        var job = Assert.Single(jobs);
        Assert.Equal(JobStatus.Completed, job.Status);
        Assert.Equal(2, job.SourceFilePaths.Count);
        using var pdf = PdfReader.Open(job.OutputPath, PdfDocumentOpenMode.Import);
        Assert.Equal(2, pdf.PageCount);
        Assert.Equal(240, pdf.Pages[0].Width.Point, 1);
        Assert.Equal(120, pdf.Pages[1].Width.Point, 1);
        Assert.All(files, f => Assert.True(File.Exists(f)));
        Assert.Single(Directory.GetFiles(_dir, "*.pdf"));
        string? qa = Environment.GetEnvironmentVariable("FLIQUORA_QA_DIR");
        if (!string.IsNullOrEmpty(qa))
        {
            Directory.CreateDirectory(qa);
            File.Copy(job.OutputPath, Path.Combine(qa, "combined.pdf"), true);
            foreach (string file in files) File.Copy(file, Path.Combine(qa, Path.GetFileName(file)), true);
        }
        return job.OutputPath;
    }

    private async Task<ConversionResult> Run(string input, string id, bool tool = true, string pages = "") =>
        await new PdfConverter().ExecuteAsync(new ConversionJob { SourceFilePath = input,
            Target = new WheelTarget(id, id, id, isTool: tool) { PageSelection = pages } }, CancellationToken.None, null);

    [Theory]
    [InlineData("pdf")]
    [InlineData("createPDF")]
    public async Task Multiple_Images_Create_One_Pdf_In_Selection_Order(string id) => await Combined(id);

    [Theory]
    [InlineData("png", "PNG")]
    [InlineData("jpg", "JPEG")]
    public async Task Pdf_Exports_Every_Page_As_A_Real_Image(string id, string format)
    {
        var result = await Run(await Combined(), id, false);
        Assert.True(result.Success, result.Message);
        var files = Directory.GetFiles(result.OutputPath, "*." + id).OrderBy(p => p).ToArray();
        Assert.Equal(2, files.Length);
        using var first = new MagickImage(files[0]);
        using var second = new MagickImage(files[1]);
        Assert.Equal(format, first.Format.ToString().ToUpperInvariant());
        Assert.True(first.Width > first.Height);
        Assert.True(second.Width < second.Height);
        var pixels = first.GetPixels();
        Assert.True(pixels.GetPixel(10, 10).ToColor()!.R > pixels.GetPixel(10, 10).ToColor()!.B);
    }

    [Fact]
    public async Task Pdf_Splits_And_Merges_Into_One_Job()
    {
        var split = await Run(await Combined(), "splitPDF");
        Assert.True(split.Success, split.Message);
        var files = Directory.GetFiles(split.OutputPath, "*.pdf").OrderBy(p => p).ToArray();
        Assert.Equal(2, files.Length);
        var jobs = await new JobQueueService().EnqueueBatchAsync(files, new WheelTarget("mergePDF", "MERGE", "Merge", isTool: true));
        var job = Assert.Single(jobs);
        Assert.Equal(JobStatus.Completed, job.Status);
        using var merged = PdfReader.Open(job.OutputPath, PdfDocumentOpenMode.Import);
        Assert.Equal(2, merged.PageCount);
    }

    [Theory]
    [InlineData("rotatePDF")]
    [InlineData("reversePDF")]
    [InlineData("metadata")]
    [InlineData("compress")]
    public async Task Pdf_Tools_Write_Valid_Documents_And_Preserve_Original(string id)
    {
        string input = await Combined();
        byte[] original = File.ReadAllBytes(input);
        var result = await Run(input, id);
        Assert.True(result.Success, result.Message);
        using var pdf = PdfReader.Open(result.OutputPath, PdfDocumentOpenMode.Import);
        Assert.Equal(2, pdf.PageCount);
        if (id == "rotatePDF") Assert.Equal(90, pdf.Pages[0].Rotate);
        if (id == "reversePDF") Assert.Equal(120, pdf.Pages[0].Width.Point, 1);
        Assert.Equal(original, File.ReadAllBytes(input));
        using var stream = File.OpenRead(result.OutputPath);
        using var rendered = PDFtoImage.Conversion.ToImage(stream);
        Assert.True(rendered.Width > 0);
    }

    [Fact]
    public async Task Page_Selection_Extracts_And_Reorders()
    {
        var result = await Run(await Combined(), "pagesPDF", pages: "2,1,2");
        Assert.True(result.Success, result.Message);
        using var pdf = PdfReader.Open(result.OutputPath, PdfDocumentOpenMode.Import);
        Assert.Equal(3, pdf.PageCount);
        Assert.Equal(120, pdf.Pages[0].Width.Point, 1);
        Assert.Equal(240, pdf.Pages[1].Width.Point, 1);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("3")]
    [InlineData("2-1")]
    [InlineData("")]
    public void Bad_Page_Selections_Are_Rejected(string selection) => Assert.Throws<ArgumentException>(() => PdfConverter.ParsePages(selection, 2));

    [Theory]
    [InlineData("txt")]
    [InlineData("md")]
    public async Task Pdf_Extracts_Selectable_Text(string id)
    {
        var builder = new PdfDocumentBuilder();
        var page = builder.AddPage(UglyToad.PdfPig.Content.PageSize.A4);
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        page.AddText("Fliquora offline PDF test", 14, new PdfPoint(30, 700), font);
        string input = Path.Combine(_dir, "text.pdf");
        File.WriteAllBytes(input, builder.Build());
        var result = await Run(input, id, false);
        Assert.True(result.Success, result.Message);
        Assert.Contains("Fliquora offline PDF test", File.ReadAllText(result.OutputPath));
    }

    [Fact]
    public async Task Invalid_Pdf_Fails_Without_Leftover_Output()
    {
        string input = Path.Combine(_dir, "broken.pdf");
        File.WriteAllText(input, "not a PDF");
        var result = await Run(input, "splitPDF");
        Assert.False(result.Success);
        Assert.Equal(new[] { input }, Directory.GetFiles(_dir));
        Assert.Empty(Directory.GetDirectories(_dir));
    }

    [Theory]
    [InlineData("webp", "WebP")]
    [InlineData("avif", "Avif")]
    [InlineData("ico", "Ico")]
    public async Task Modern_Image_Formats_Are_Actually_Encoded(string extension, string format)
    {
        string input = Image("modern.png", 128, 96, MagickColors.Orange);
        var jobs = await new JobQueueService().EnqueueBatchAsync(new[] { input }, new WheelTarget(extension, extension, extension));
        var job = Assert.Single(jobs);
        Assert.Equal(JobStatus.Completed, job.Status);
        using var image = new MagickImage(job.OutputPath);
        Assert.Equal(format.ToLowerInvariant(), image.Format.ToString().ToLowerInvariant());
    }

    [Theory]
    [InlineData("cropImage", 100, 100)]
    [InlineData("rotateImage", 100, 200)]
    [InlineData("flipImage", 200, 100)]
    [InlineData("editImage", 200, 100)]
    [InlineData("metadata", 200, 100)]
    public async Task Image_Tools_Are_Routed_From_The_Queue(string id, uint width, uint height)
    {
        string input = Image("tools.png", 200, 100, MagickColors.Orange);
        var jobs = await new JobQueueService().EnqueueBatchAsync(new[] { input }, new WheelTarget(id, id, id, isTool: true));
        var job = Assert.Single(jobs);
        Assert.Equal(JobStatus.Completed, job.Status);
        using var image = new MagickImage(job.OutputPath);
        Assert.Equal(width, image.Width); Assert.Equal(height, image.Height);
        if (id == "editImage")
        {
            var color = image.GetPixels().GetPixel(0, 0).ToColor()!;
            Assert.Equal(color.R, color.G); Assert.Equal(color.G, color.B);
        }
    }

    [Fact]
    public void Wheels_Expose_Working_Pdf_And_Image_Tools()
    {
        Assert.Contains(FliquoraCatalog.GetTargets(new[] { "a.pdf" }, WheelType.Tools), t => t.Id == "splitPDF");
        Assert.Contains(FliquoraCatalog.GetTargets(new[] { "a.pdf" }, WheelType.Conversions), t => t.Id == "png");
        Assert.Contains(FliquoraCatalog.GetTargets(new[] { "a.pdf", "b.pdf" }, WheelType.Tools), t => t.Id == "mergePDF");
        Assert.Contains(FliquoraCatalog.GetTargets(Array.Empty<string>(), WheelType.Tools), t => t.Id == "cropImage");
        Assert.Contains(FliquoraCatalog.GetTargets(new[] { "a.png", "b.jpg" }, WheelType.Tools), t => t.Id == "createPDF" && t.Name.Contains("one PDF"));
    }

    [Fact]
    public async Task Failed_Combined_Conversion_Cleans_Staging_And_Preserves_All_Sources()
    {
        string valid = Image("valid.png", 60, 40, MagickColors.Orange);
        string invalid = Path.Combine(_dir, "invalid.png");
        File.WriteAllText(invalid, "broken image");
        var jobs = await new JobQueueService().EnqueueBatchAsync(new[] { valid, invalid }, new WheelTarget("pdf", "PDF", "PDF"));
        Assert.Equal(JobStatus.Failed, Assert.Single(jobs).Status);
        Assert.Empty(Directory.GetFiles(_dir, "*.pdf"));
        Assert.Empty(Directory.GetFiles(_dir, ".fliquora-*"));
        Assert.True(File.Exists(valid)); Assert.True(File.Exists(invalid));
    }

    [Fact]
    public async Task Existing_Outputs_Are_Never_Overwritten()
    {
        string input = await Combined();
        var first = await Run(input, "rotatePDF");
        Assert.True(first.Success, first.Message);
        byte[] original = File.ReadAllBytes(first.OutputPath);
        var second = await Run(input, "rotatePDF");
        Assert.True(second.Success, second.Message);
        Assert.NotEqual(first.OutputPath, second.OutputPath);
        Assert.Equal(original, File.ReadAllBytes(first.OutputPath));
    }

    [Fact]
    public async Task Image_Only_Pdf_Text_Export_Explains_Ocr_Requirement()
    {
        var result = await Run(await Combined(), "txt", false);
        Assert.False(result.Success);
        Assert.Contains("OCR", result.Message);
        Assert.Empty(Directory.GetFiles(_dir, "*.txt"));
    }

    [Theory]
    [InlineData("webp")]
    [InlineData("avif")]
    [InlineData("heic")]
    public async Task Modern_Image_Inputs_Support_Tools_And_Combined_Pdf(string extension)
    {
        string input;
        uint expectedWidth = 60;
        if (extension == "heic")
        {
            string fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "example.heic");
            if (!File.Exists(fixture)) return;
            input = Path.Combine(_dir, "input.heic");
            File.Copy(fixture, input, true);
            using var source = new MagickImage(input);
            expectedWidth = source.Width / 2;
        }
        else input = Image("input." + extension, 120, 80, MagickColors.Orange);
        string second = Image("second.png", 80, 120, MagickColors.DodgerBlue);
        var jobs = await new JobQueueService().EnqueueBatchAsync(new[] { input, second }, new WheelTarget("pdf", "PDF", "PDF"));
        Assert.Equal(JobStatus.Completed, Assert.Single(jobs).Status);
        using var pdf = PdfReader.Open(jobs[0].OutputPath, PdfDocumentOpenMode.Import);
        Assert.Equal(2, pdf.PageCount);
        var tools = await new JobQueueService().EnqueueBatchAsync(new[] { input }, new WheelTarget("resize50", "50%", "Resize", isTool: true));
        Assert.Equal(JobStatus.Completed, Assert.Single(tools).Status);
        using var resized = new MagickImage(tools[0].OutputPath);
        Assert.Equal(expectedWidth, resized.Width);
    }

    [Theory][InlineData(100)][InlineData(4000)]
    public async Task Output_Publication_Retries_A_Temporary_Windows_File_Lock(int holdMilliseconds)
    {
        using var output = new GeneratedOutput();
        string stage = output.File(_dir, "locked", "txt");
        File.WriteAllText(stage, "complete output");
        using var held = new FileStream(stage, FileMode.Open, FileAccess.Read, FileShare.None);
        var publishing = Task.Run(() => output.Commit());
        await Task.Delay(holdMilliseconds);
        Assert.False(publishing.IsCompleted);
        held.Dispose();
        string result = await publishing;
        Assert.Equal("complete output", File.ReadAllText(result));
    }

    [Fact]
    public async Task Output_Lock_Retry_Can_Be_Cancelled_Without_Publishing()
    {
        using var output = new GeneratedOutput(); string stage = output.File(_dir, "cancelled", "txt"); File.WriteAllText(stage, "complete output");
        using var held = new FileStream(stage, FileMode.Open, FileAccess.Read, FileShare.None);
        using var cancellation = new CancellationTokenSource();
        var publishing = Task.Run(() => output.Commit(cancellation.Token));
        cancellation.CancelAfter(150);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await publishing);
        Assert.False(File.Exists(Path.Combine(_dir, "cancelled.txt"))); Assert.Single(Directory.GetFiles(_dir));
    }

    [Theory][InlineData(0)][InlineData(90)][InlineData(180)][InlineData(270)]
    public async Task Pdf_Crop_Uses_The_Visible_Rotated_Page_And_Preserves_Original(int rotation)
    {
        string imageFile=Path.Combine(_dir,"quadrants.png");
        using(var image=new MagickImage(MagickColors.Red,400,200))
        {
            using var green=new MagickImage(MagickColors.Lime,200,100);using var blue=new MagickImage(MagickColors.Blue,200,100);using var yellow=new MagickImage(MagickColors.Yellow,200,100);
            image.Composite(green,200,0,CompositeOperator.Over);image.Composite(blue,0,100,CompositeOperator.Over);image.Composite(yellow,200,100,CompositeOperator.Over);image.Write(imageFile);
        }
        var created=await new PdfConverter().ExecuteAsync(new(){SourceFilePath=imageFile,Target=new("pdf","PDF","PDF")},default,null);Assert.True(created.Success,created.Message);
        using(var pdf=PdfReader.Open(created.OutputPath,PdfDocumentOpenMode.Modify)){pdf.Pages[0].Rotate=rotation;pdf.Save(created.OutputPath);}
        byte[] original=File.ReadAllBytes(created.OutputPath);
        var result=await new PdfConverter().ExecuteAsync(new(){SourceFilePath=created.OutputPath,Target=new("cropPDF","CROP","Crop PDF",isTool:true){CropLeft=.1,CropTop=.1,CropWidth=.3,CropHeight=.3}},default,null);
        Assert.True(result.Success,result.Message);Assert.Equal(original,File.ReadAllBytes(created.OutputPath));
        using var rendered=DocumentScan.ReadPreview(result.OutputPath);var color=rendered.GetPixels().GetPixel((int)rendered.Width/2,(int)rendered.Height/2).ToColor()!;
        if(rotation==0)Assert.True(color.R>220&&color.G<30&&color.B<30);
        if(rotation==90)Assert.True(color.B>220&&color.R<30&&color.G<30);
        if(rotation==180)Assert.True(color.R>220&&color.G>220&&color.B<30);
        if(rotation==270)Assert.True(color.G>220&&color.R<30&&color.B<30);
        string? qa=Environment.GetEnvironmentVariable("FLIQUORA_UI_QA_DIR");if(qa!=null){Directory.CreateDirectory(qa);rendered.Write(Path.Combine(qa,$"pdf-crop-{rotation}.png"));}
    }
    [Fact]
    public async Task Pdf_Crop_Keeps_Selectable_Text_And_Rejects_Invalid_Regions()
    {
        string source=Path.Combine(_dir,"text.pdf");var builder=new PdfDocumentBuilder();var page=builder.AddPage(UglyToad.PdfPig.Content.PageSize.A4);var font=builder.AddStandard14Font(Standard14Font.Helvetica);page.AddText("Selectable text remains",14,new PdfPoint(100,600),font);File.WriteAllBytes(source,builder.Build());
        var result=await new PdfConverter().ExecuteAsync(new(){SourceFilePath=source,Target=new("cropPDF","CROP","Crop",isTool:true){CropLeft=.05,CropTop=.05,CropWidth=.9,CropHeight=.9}},default,null);
        Assert.True(result.Success,result.Message);using var output=UglyToad.PdfPig.PdfDocument.Open(result.OutputPath);Assert.Contains("Selectable text",output.GetPage(1).Text);
        int count=Directory.GetFiles(_dir).Length;
        var invalid=await new PdfConverter().ExecuteAsync(new(){SourceFilePath=source,Target=new("cropPDF","CROP","Crop",isTool:true){CropLeft=.9,CropTop=0,CropWidth=.5,CropHeight=1}},default,null);
        Assert.False(invalid.Success);Assert.Equal(count,Directory.GetFiles(_dir).Length);
    }
    [Theory][InlineData("color")][InlineData("gray")][InlineData("bw")]
    public async Task Scan_Style_Combines_Photos_Into_One_Pdf_And_Enhances_Pixels(string mode)
    {
        string first=Path.Combine(_dir,"paper.png");
        using(var paper=new MagickImage(new MagickColor("#d8cbb4"),500,300))
        {
            new Drawables().FillColor(new MagickColor("#403324")).Rectangle(50,45,430,60).Rectangle(50,85,380,100).Rectangle(50,125,450,140).Draw(paper);paper.Write(first);
        }
        string second=Image("second.png",300,500,MagickColors.White);byte[] original=File.ReadAllBytes(first);
        var jobs=await new JobQueueService().EnqueueBatchAsync(new[]{first,second},new("scanPDF","SCAN PDF","Scan",isTool:true){ScanMode=mode,ScanDeskew=true});var job=Assert.Single(jobs);Assert.True(job.Status==JobStatus.Completed,job.ErrorMessage);Assert.Equal(original,File.ReadAllBytes(first));
        using var pdf=PdfReader.Open(job.OutputPath,PdfDocumentOpenMode.Import);Assert.Equal(2,pdf.PageCount);
        using(var stream=File.OpenRead(job.OutputPath))
        using(var page=PDFtoImage.Conversion.ToImage(stream,page:1,options:new(Dpi:72)))
        {var pixel=page.GetPixel(page.Width/2,page.Height/2);Assert.True(pixel.Red>245&&pixel.Green>245&&pixel.Blue>245,"Blank white pages must stay white.");}
        using var preview=DocumentScan.ReadPreview(job.OutputPath);var sample=preview.GetPixels().GetPixel(10,10).ToColor()!;
        if(mode!="color")Assert.True(Math.Abs(sample.R-sample.G)<3&&Math.Abs(sample.G-sample.B)<3);
        if(mode=="bw")Assert.True(sample.R>245,$"Background pixel R={sample.R}, G={sample.G}, B={sample.B}");
        string? qa=Environment.GetEnvironmentVariable("FLIQUORA_UI_QA_DIR");if(qa!=null){Directory.CreateDirectory(qa);preview.Write(Path.Combine(qa,$"scan-{mode}.png"));File.Copy(job.OutputPath,Path.Combine(qa,$"scan-{mode}.pdf"),true);}
    }
    [Fact]
    public async Task Scanning_A_Pdf_Keeps_Page_Count_And_Invalid_Style_Leaves_No_Output()
    {
        string source=await Combined();byte[] original=File.ReadAllBytes(source);
        var result=await new PdfConverter().ExecuteAsync(new(){SourceFilePath=source,Target=new("scanPDF","SCAN PDF","Scan",isTool:true){ScanDeskew=false}},default,null);
        Assert.True(result.Success,result.Message);using var pdf=PdfReader.Open(result.OutputPath,PdfDocumentOpenMode.Import);Assert.Equal(2,pdf.PageCount);Assert.Equal(original,File.ReadAllBytes(source));
        int count=Directory.GetFiles(_dir).Length;
        var invalid=await new PdfConverter().ExecuteAsync(new(){SourceFilePath=source,Target=new("scanPDF","SCAN PDF","Scan",isTool:true){ScanMode="unknown"}},default,null);Assert.False(invalid.Success);Assert.Equal(count,Directory.GetFiles(_dir).Length);
    }
    [Theory][InlineData(false)][InlineData(true)]
    public async Task Near_Uniform_Jpeg_Pages_Are_Not_Stretched_To_Black(bool deskew)
    {
        string image=Image("solid.png",300,200,MagickColors.Teal);
        var pdf=await new PdfConverter().ExecuteAsync(new(){SourceFilePath=image,Target=new("pdf","PDF","PDF")},default,null);Assert.True(pdf.Success,pdf.Message);
        using var preview=DocumentScan.ReadPreview(pdf.OutputPath);preview.Thumbnail(1400,1400);using var input=new MagickImage(preview.ToByteArray(MagickFormat.Png));DocumentScan.Apply(input,new(){ScanMode="gray",ScanDeskew=deskew});
        var pixel=input.GetPixels().GetPixel((int)input.Width/2,(int)input.Height/2).ToColor()!;Assert.True(pixel.R>20,$"Near-uniform input became black: {pixel.R}");
    }
}
