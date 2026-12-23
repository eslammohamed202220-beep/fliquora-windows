using System.IO;
using System.IO.Compression;
using System.Text;
using ImageMagick;
using Fliquora.Core.Converters;
using Fliquora.Core.Models;
using Fliquora.Core.Services;

namespace Fliquora.Tests;

public sealed class OfficeNativeWorkflowTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "FliquoraNativeOffice_" + Guid.NewGuid().ToString("N"));
    public OfficeNativeWorkflowTests() => Directory.CreateDirectory(_root);
    public void Dispose() => Directory.Delete(_root, true);
    private string Copy(string extension)
    {
        string source = Path.Combine(_root, Guid.NewGuid().ToString("N") + "." + extension);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "sample." + extension), source);
        return source;
    }
    private static void Part(string source, string path, string contents)
    {
        using var zip = ZipFile.Open(source, ZipArchiveMode.Update);
        zip.GetEntry(path)?.Delete();
        using var writer = new StreamWriter(zip.CreateEntry(path).Open(), new UTF8Encoding(false));
        writer.Write(contents);
    }

    [Theory][InlineData("xlsx")][InlineData("pptx")]
    public void Empty_Embedding_Directories_Are_Not_Executable_Objects(string extension)
    {
        string source = Copy(extension);
        using (var package = ZipFile.Open(source, ZipArchiveMode.Update)) package.CreateEntry(extension == "xlsx" ? "xl/embeddings/" : "ppt/embeddings/");
        OfficeConverter.ValidateDocument(source);
    }

    [Fact]
    public void Ordinary_Hyperlinks_Are_Allowed_But_Linked_Content_And_Active_Parts_Are_Rejected()
    {
        string source = Copy("xlsx");
        Part(source, "xl/worksheets/_rels/sheet1.xml.rels", "<Relationships><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink\" TargetMode=\"External\" Target=\"https://example.com/\"/></Relationships>");
        OfficeConverter.ValidateDocument(source);
        Part(source, "xl/worksheets/_rels/sheet1.xml.rels", "<Relationships><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/image\" TargetMode=\"External\" Target=\"https://example.com/remote.png\"/></Relationships>");
        Assert.Contains("external", Assert.Throws<InvalidDataException>(() => OfficeConverter.ValidateDocument(source)).Message);
        source = Copy("pptx"); Part(source, "ppt/embeddings/oleObject1.bin", "not an allowed chart workbook");
        Assert.Throws<InvalidDataException>(() => OfficeConverter.ValidateDocument(source));
        source = Copy("xlsx"); Part(source, "xl/vbaProject.bin", "not a real macro");
        Assert.Throws<InvalidDataException>(() => OfficeConverter.ValidateDocument(source));
    }

    [Fact]
    public void Passive_Embedded_Chart_Workbooks_Are_Inspected_Recursively()
    {
        string source = Copy("pptx");
        using (var package = ZipFile.Open(source, ZipArchiveMode.Update))
        using (var stream = package.CreateEntry("ppt/embeddings/chart.xlsx").Open())
        using (var workbook = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "sample.xlsx"))) workbook.CopyTo(stream);
        OfficeConverter.ValidateDocument(source);
        string active = Copy("xlsx"); Part(active, "xl/vbaProject.bin", "not a real macro");
        using (var package = ZipFile.Open(source, ZipArchiveMode.Update))
        {
            package.GetEntry("ppt/embeddings/chart.xlsx")!.Delete();
            using var output = package.CreateEntry("ppt/embeddings/chart.xlsx").Open(); using var input = File.OpenRead(active); input.CopyTo(output);
        }
        Assert.Throws<InvalidDataException>(() => OfficeConverter.ValidateDocument(source));
    }

    [Theory]
    [InlineData("WEBSERVICE(\"https://example.com\")")]
    [InlineData("_xlfn.RTD(\"server\",\"\",\"data\")")]
    [InlineData("cmd|' /C anything'!A0")]
    public void External_Formula_After_An_Ordinary_Formula_Is_Rejected(string formula)
    {
        string source = Copy("xlsx");
        Part(source, "xl/worksheets/sheet1.xml", "<worksheet><f>SUM(A1:A2)</f><f>" + System.Security.SecurityElement.Escape(formula) + "</f></worksheet>");
        Assert.Throws<InvalidDataException>(() => OfficeConverter.ValidateDocument(source));
    }

    [Theory][InlineData("../escape.xml")][InlineData("xl/../escape.xml")][InlineData("xl\\escape.xml")]
    public void Unsafe_Package_Paths_Are_Rejected(string path)
    {
        string source = Copy("xlsx"); Part(source, path, "<data/>");
        Assert.Throws<InvalidDataException>(() => OfficeConverter.ValidateDocument(source));
    }

    [Fact]
    public async Task Missing_Images_And_Cancellation_Leave_No_Partial_Output()
    {
        string source = Copy("xlsx");
        using (var zip = ZipFile.Open(source, ZipArchiveMode.Update))
            foreach (var part in zip.Entries.Where(e => e.FullName.StartsWith("xl/media/", StringComparison.OrdinalIgnoreCase)).ToArray()) part.Delete();
        var job = new ConversionJob { SourceFilePath = source, Target = new("officeImages", "IMAGES", "Images") };
        var result = await new OfficeNativeConverter().ExecuteAsync(job, default, null);
        Assert.False(result.Success); Assert.Contains("No embedded", result.Message);
        Assert.Empty(Directory.GetDirectories(_root)); Assert.Single(Directory.GetFiles(_root));
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new OfficeNativeConverter().ExecuteAsync(job, cancelled.Token, null));
        Assert.Empty(Directory.GetDirectories(_root)); Assert.Single(Directory.GetFiles(_root));
    }

    [Theory][InlineData("sheetsCSV")][InlineData("sheetsTSV")][InlineData("workbookSummary")]
    public async Task Workbook_Tools_Work_Without_Office_And_Keep_Original_Bytes(string tool)
    {
        string source = Copy("xlsx"); byte[] original = File.ReadAllBytes(source);
        var jobs = await new JobQueueService().EnqueueBatchAsync(new[] { source }, new(tool, tool, tool, isTool: true));
        var job = Assert.Single(jobs); Assert.Equal(JobStatus.Completed, job.Status); Assert.Equal(original, File.ReadAllBytes(source));
        if (tool == "workbookSummary") Assert.Contains("formulas", File.ReadAllText(job.OutputPath));
        else
        {
            var files = Directory.GetFiles(job.OutputPath); Assert.Equal(2, files.Length);
            Assert.Contains(files, path => File.ReadAllText(path).Contains("42"));
            Assert.All(files, path => Assert.EndsWith(tool == "sheetsTSV" ? ".tsv" : ".csv", path));
        }
        Assert.Contains(FliquoraCatalog.GetTargets(new[] { source }, tool=="workbookSummary"?WheelType.Tools:WheelType.Conversions), t => t.Id == tool);
    }

    [Fact]
    public async Task Native_Tabular_Exports_Keep_Blank_Cells_And_Quote_Formula_Like_Text()
    {
        string source = Copy("xlsx");
        Part(source, "xl/worksheets/sheet1.xml", "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData><row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>=UNTRUSTED()</t></is></c><c r=\"C1\"><v>-42</v></c></row><row r=\"3\"><c r=\"B3\" t=\"inlineStr\"><is><t>A,B</t></is></c></row></sheetData></worksheet>");
        var result = await new OfficeNativeConverter().ExecuteAsync(new() { SourceFilePath = source, Target = new("sheetsCSV", "CSV", "CSV") }, default, null);
        Assert.True(result.Success, result.Message);
        string text = File.ReadAllText(Directory.GetFiles(result.OutputPath).Order().First());
        Assert.Contains("\"'=UNTRUSTED()\",\"\",\"-42\"", text);
        Assert.Contains("\"\",\"\",\"\"", text); Assert.Contains("\"A,B\"", text);
    }

    [Fact]
    public async Task Presentation_Text_Uses_Declared_Slide_Order()
    {
        string source = Copy("pptx");
        Part(source, "ppt/presentation.xml", "<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><p:sldIdLst><p:sldId id=\"257\" r:id=\"rIdSecond\"/><p:sldId id=\"256\" r:id=\"rIdFirst\"/></p:sldIdLst></p:presentation>");
        Part(source, "ppt/_rels/presentation.xml.rels", "<Relationships><Relationship Id=\"rIdFirst\" Target=\"slides/slide1.xml\"/><Relationship Id=\"rIdSecond\" Target=\"slides/slide2.xml\"/></Relationships>");
        Part(source, "ppt/slides/slide1.xml", "<slide><p><t>FIRST CONTENT</t></p></slide>");
        Part(source, "ppt/slides/slide2.xml", "<slide><p><t>SECOND CONTENT</t></p></slide>");
        var result = await new OfficeNativeConverter().ExecuteAsync(new() { SourceFilePath = source, Target = new("presentationText", "TXT", "Text") }, default, null);
        Assert.True(result.Success, result.Message); string text = File.ReadAllText(result.OutputPath);
        Assert.True(text.IndexOf("SECOND CONTENT", StringComparison.Ordinal) < text.IndexOf("FIRST CONTENT", StringComparison.Ordinal));
    }

    [Theory][InlineData("xlsx")][InlineData("pptx")]
    public async Task Embedded_Image_Extraction_Produces_Real_Images_Without_Office(string extension)
    {
        string source = Copy(extension);
        using (var package = ZipFile.Open(source, ZipArchiveMode.Update))
        using (var stream = package.CreateEntry((extension == "xlsx" ? "xl" : "ppt") + "/media/test-image.png").Open())
        using (var image = new MagickImage(MagickColors.Teal, 24, 18)) image.Write(stream, MagickFormat.Png);
        byte[] original = File.ReadAllBytes(source);
        var result = await new OfficeNativeConverter().ExecuteAsync(new() { SourceFilePath = source, Target = new("officeImages", "IMAGES", "Images", isTool: true) }, default, null);
        Assert.True(result.Success, result.Message); Assert.Equal(original, File.ReadAllBytes(source));
        Assert.Contains(Directory.GetFiles(result.OutputPath), path => { using var image = new MagickImage(path); return image.Width == 24 && image.Height == 18; });
    }
}
