using System.IO;
using System.IO.Compression;
using System.Text;
using ImageMagick;
using PdfSharp.Pdf.IO;
using Fliquora.Core.Converters;
using Fliquora.Core.Models;
using Fliquora.Core.Services;

namespace Fliquora.Tests;

public sealed class WordWorkflowTests : IDisposable
{
    private readonly string _root=Path.Combine(Path.GetTempPath(),"FliquoraWord_"+Guid.NewGuid().ToString("N"));
    public WordWorkflowTests()=>Directory.CreateDirectory(_root);
    public void Dispose(){if(Directory.Exists(_root))Directory.Delete(_root,true);}
    private string Document()
    {
        string file=Path.Combine(_root,"sample.docx");
        using var package=ZipFile.Open(file,ZipArchiveMode.Create);
        void Part(string name,string xml){using var writer=new StreamWriter(package.CreateEntry(name).Open(),new UTF8Encoding(false));writer.Write(xml);}
        Part("[Content_Types].xml","""
            <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Default Extension="png" ContentType="image/png"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/><Override PartName="/docProps/core.xml" ContentType="application/vnd.openxmlformats-package.core-properties+xml"/></Types>
            """);
        Part("_rels/.rels","""
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/><Relationship Id="rId2" Type="http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties" Target="docProps/core.xml"/></Relationships>
            """);
        Part("word/document.xml","""
            <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body><w:p><w:r><w:t>Fliquora Word Test</w:t></w:r></w:p><w:p><w:r><w:t>مرحبا &lt;script&gt; &amp; more</w:t></w:r></w:p><w:tbl><w:tr><w:tc><w:p><w:r><w:t>Cell text</w:t></w:r></w:p></w:tc></w:tr></w:tbl><w:sectPr><w:pgSz w:w="12240" w:h="15840"/><w:pgMar w:top="1440" w:right="1440" w:bottom="1440" w:left="1440"/></w:sectPr></w:body></w:document>
            """);
        Part("docProps/core.xml","""
            <cp:coreProperties xmlns:cp="http://schemas.openxmlformats.org/package/2006/metadata/core-properties" xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:creator>Private Author</dc:creator><cp:lastModifiedBy>Private Editor</cp:lastModifiedBy></cp:coreProperties>
            """);
        using var image=new MagickImage(MagickColors.Teal,20,10);using var png=package.CreateEntry("word/media/image1.png").Open();image.Write(png,MagickFormat.Png);
        return file;
    }
    [Theory][InlineData("wordText")][InlineData("wordHtml")][InlineData("documentSummary")][InlineData("officeImages")][InlineData("cleanOfficeProperties")]
    public async Task Native_Word_Operations_Produce_Real_Results_And_Preserve_Source(string operation)
    {
        string source=Document();byte[] original=File.ReadAllBytes(source);
        var jobs=await new JobQueueService().EnqueueBatchAsync(new[]{source},new(operation,operation,operation));var job=Assert.Single(jobs);
        Assert.Equal(JobStatus.Completed,job.Status);Assert.Equal(original,File.ReadAllBytes(source));
        if(operation=="officeImages"){using var image=new MagickImage(Assert.Single(Directory.GetFiles(job.OutputPath)));Assert.Equal(20u,image.Width);}
        else if(operation=="cleanOfficeProperties")
        {
            OfficeConverter.ValidateDocument(job.OutputPath);using var clean=ZipFile.OpenRead(job.OutputPath);
            using var reader=new StreamReader(clean.GetEntry("docProps/core.xml")!.Open());Assert.DoesNotContain("Private",reader.ReadToEnd());
            using var input=ZipFile.OpenRead(source);using var body=new StreamReader(input.GetEntry("word/document.xml")!.Open());using var result=new StreamReader(clean.GetEntry("word/document.xml")!.Open());Assert.Equal(body.ReadToEnd(),result.ReadToEnd());
        }
        else
        {
            string content=File.ReadAllText(job.OutputPath);
            if(operation=="documentSummary"){Assert.Contains("Tables: 1",content);Assert.Contains("Body paragraphs: 3",content);}
            else if(operation=="wordHtml"){Assert.Contains("&lt;script&gt;",content);Assert.DoesNotContain("<script>",content);Assert.Contains("Cell text",content);}
            else{Assert.Contains("مرحبا",content);Assert.Contains("Cell text",content);}
        }
    }
    [OfficeTheory("word")][InlineData("wordPDF")]
    public async Task Word_Layout_Pdf_Is_Real_And_Does_Not_Change_The_Document(string operation)
    {
        string source=Document();byte[] original=File.ReadAllBytes(source);
        var result=await new OfficeConverter().ExecuteAsync(new(){SourceFilePath=source,Target=new(operation,"PDF","Word PDF")},default,null);
        Assert.True(result.Success,result.Message);using var pdf=PdfReader.Open(result.OutputPath,PdfDocumentOpenMode.Import);Assert.Equal(1,pdf.PageCount);Assert.Equal(original,File.ReadAllBytes(source));
    }
    [Theory][InlineData("xlsx")][InlineData("pptx")]
    public async Task Office_Tools_Differ_From_Conversions_And_Clean_Properties_Keep_Content(string extension)
    {
        string source=Path.Combine(_root,"sample."+extension);File.Copy(Path.Combine(AppContext.BaseDirectory,"Fixtures","sample."+extension),source);
        var converts=FliquoraCatalog.GetTargets(new[]{source},WheelType.Conversions);var tools=FliquoraCatalog.GetTargets(new[]{source},WheelType.Tools);
        Assert.DoesNotContain(tools,t=>converts.Any(c=>c.Id==t.Id)&&t.Id!="zip");Assert.Contains(tools,t=>t.Id=="cleanOfficeProperties");
        byte[] original=File.ReadAllBytes(source);
        var result=await new OfficeNativeConverter().ExecuteAsync(new(){SourceFilePath=source,Target=tools.Single(t=>t.Id=="cleanOfficeProperties")},default,null);
        Assert.True(result.Success,result.Message);OfficeConverter.ValidateDocument(result.OutputPath);Assert.Equal(original,File.ReadAllBytes(source));
        using var before=ZipFile.OpenRead(source);using var after=ZipFile.OpenRead(result.OutputPath);
        foreach(var entry in before.Entries.Where(e=>!e.FullName.StartsWith("docProps/")))
        {using var a=entry.Open();using var b=after.GetEntry(entry.FullName)!.Open();using var bytesA=new MemoryStream();using var bytesB=new MemoryStream();a.CopyTo(bytesA);b.CopyTo(bytesB);Assert.Equal(bytesA.ToArray(),bytesB.ToArray());}
        if(extension=="pptx")
        {
            var summary=await new OfficeNativeConverter().ExecuteAsync(new(){SourceFilePath=source,Target=tools.Single(t=>t.Id=="presentationSummary")},default,null);
            Assert.True(summary.Success,summary.Message);Assert.Contains("Slides: 2",File.ReadAllText(summary.OutputPath));
        }
    }
    [Fact]
    public void Word_Rejects_Macros_External_Fields_And_Allows_Ordinary_Hyperlink_Fields()
    {
        string source=Document();
        void Body(string instruction)
        {
            using var zip=ZipFile.Open(source,ZipArchiveMode.Update);zip.GetEntry("word/document.xml")!.Delete();using var writer=new StreamWriter(zip.CreateEntry("word/document.xml").Open());writer.Write("<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body><w:p>"+instruction+"</w:p></w:body></w:document>");
        }
        Body("<w:r><w:instrText> HYPERLINK https://example.com </w:instrText></w:r>");OfficeConverter.ValidateDocument(source);
        Body("<w:r><w:instrText> DDE</w:instrText></w:r><w:r><w:instrText>AUTO cmd </w:instrText></w:r>");Assert.Throws<InvalidDataException>(()=>OfficeConverter.ValidateDocument(source));
        Body("<w:fldSimple w:instr=\"INCLUDETEXT remote.txt\"/>");Assert.Throws<InvalidDataException>(()=>OfficeConverter.ValidateDocument(source));
        Body("");using(var zip=ZipFile.Open(source,ZipArchiveMode.Update))zip.CreateEntry("word/vbaProject.bin");Assert.Throws<InvalidDataException>(()=>OfficeConverter.ValidateDocument(source));
    }
}
