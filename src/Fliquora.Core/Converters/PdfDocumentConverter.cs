using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Xml.Linq;
using Fliquora.Core.Models;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using Tesseract;

namespace Fliquora.Core.Converters;

public sealed class PdfDocumentConverter : IFileConverter
{
    public bool CanHandle(string source, WheelTarget target) => PdfConverter.IsPdf(source) && !target.IsTool && !target.IsAction && target.Id is "docx" or "html" or "rtf";
    public Task<ConversionResult> ExecuteAsync(ConversionJob job, CancellationToken ct, IProgress<double>? progress) => Task.Run(async () =>
    {
        using var output = new GeneratedOutput(); IDisposable? reservation = null; TesseractEngine? engine = null;
        try
        {
            ct.ThrowIfCancellationRequested(); if (!CanHandle(job.SourceFilePath,job.Target)) throw new NotSupportedException("Unsupported PDF document export.");
            using var sourceLock = new FileStream(job.SourceFilePath,FileMode.Open,FileAccess.Read,FileShare.Read);
            if(sourceLock.Length>256L*1024*1024)throw new InvalidDataException("Editable document export supports PDF files up to 256 MB.");
            using var permissions = PdfSharp.Pdf.IO.PdfReader.Open(job.SourceFilePath,PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
            if (!permissions.SecuritySettings.PermitExtractContent) throw new InvalidDataException("This PDF does not permit content extraction.");
            using var pdf = UglyToad.PdfPig.PdfDocument.Open(job.SourceFilePath);
            using var renderStream=File.OpenRead(job.SourceFilePath);
            if (pdf.NumberOfPages is < 1 or > 500) throw new InvalidDataException("Editable document export supports 1–500 PDF pages.");
            var pages = new List<string>(); int recognized=0, characters=0;
            foreach (var page in pdf.GetPages())
            {
                ct.ThrowIfCancellationRequested(); string text=ContentOrderTextExtractor.GetText(page);
                if (string.IsNullOrWhiteSpace(text) && page.NumberOfImages > 0)
                {
                    if (!OcrService.Available) throw new InvalidDataException("Scanned pages need the Arabic/English OCR files. Repair the complete installation.");
                    if (job.Target.OcrLanguage is not ("ara" or "eng" or "ara+eng")) throw new ArgumentException("Choose Arabic, English or both for OCR.");
                    if (engine == null) { reservation=await OcrService.ReserveAsync(ct); engine=new TesseractEngine(OcrService.DataDirectory,job.Target.OcrLanguage,EngineMode.LstmOnly); engine.SetVariable("user_defined_dpi",200); }
                    PdfConverter.ValidateRenderPage(page.Width,page.Height,200);
                    using var bitmap=PDFtoImage.Conversion.ToImage(renderStream,page:page.Number-1,leaveOpen:true,options:new(Dpi:200));
                    using var data=bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png,100); using var pix=Pix.LoadFromMemory(data.ToArray()); using var result=engine.Process(pix,PageSegMode.Auto);
                    text=result.GetText(); recognized++;
                    if(string.IsNullOrWhiteSpace(text)) throw new InvalidDataException($"No text could be recognized on scanned page {page.Number}. Try a clearer scan; the original is unchanged.");
                }
                text=new string(text.Where(c=>!char.IsControl(c)||c is '\n' or '\r' or '\t').ToArray());
                characters=checked(characters+text.Length); if(characters>10_000_000) throw new InvalidDataException("This export exceeds the 10-million-character limit.");
                pages.Add(text); progress?.Report(.9*page.Number/pdf.NumberOfPages);
            }
            if(pages.All(string.IsNullOrWhiteSpace)) throw new InvalidDataException("This PDF has no editable text or readable scanned text.");
            string destination=output.File(job.OutputDirectory??Path.GetDirectoryName(job.SourceFilePath)!,Path.GetFileNameWithoutExtension(job.SourceFilePath),job.Target.Id);
            if(job.Target.Id=="docx") WriteDocx(destination,pages,ct);
            else if(job.Target.Id=="html") File.WriteAllText(destination,"<!doctype html><html><head><meta charset=\"utf-8\"><title>PDF text export</title><style>section{break-after:page}p{white-space:pre-wrap}</style></head><body>"+string.Concat(pages.Select(p=>"<section dir=\"auto\"><p>"+WebUtility.HtmlEncode(p)+"</p></section>"))+"</body></html>",new UTF8Encoding(false));
            else WriteRtf(destination,pages,ct);
            string final=output.Commit(ct); progress?.Report(1);
            return new ConversionResult {Success=true,OutputPath=final,Message="Editable text export. Original columns, tables, graphics and exact page layout are not preserved."+(recognized>0?$" OCR used on {recognized} scanned page(s); review recognition carefully.":"")};
        }
        catch(OperationCanceledException){throw;}
        catch(Exception ex){return new ConversionResult{Message="PDF document: "+ex.Message};}
        finally {try{engine?.Dispose();}finally{reservation?.Dispose();}}
    },ct);
    private static void WriteDocx(string path,List<string> pages,CancellationToken ct)
    {
        XNamespace w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"; var body=new XElement(w+"body");
        for(int index=0;index<pages.Count;index++)
        {
            ct.ThrowIfCancellationRequested();
            if(index>0) body.Add(new XElement(w+"p",new XElement(w+"r",new XElement(w+"br",new XAttribute(w+"type","page")))));
            foreach(string line in pages[index].Replace("\r","").Split('\n'))
            {
                bool rtl=line.Count(c=>c is >= '\u0600' and <= '\u08ff')>line.Count(c=>c is >= 'A' and <= 'Z' or >= 'a' and <= 'z');
                body.Add(new XElement(w+"p",rtl?new XElement(w+"pPr",new XElement(w+"bidi")):null,new XElement(w+"r",new XElement(w+"t",new XAttribute(XNamespace.Xml+"space","preserve"),line))));
            }
        }
        body.Add(new XElement(w+"sectPr",new XElement(w+"pgSz",new XAttribute(w+"w",11906),new XAttribute(w+"h",16838)),new XElement(w+"pgMar",new XAttribute(w+"top",1134),new XAttribute(w+"bottom",1134),new XAttribute(w+"left",1134),new XAttribute(w+"right",1134))));
        using var zip=ZipFile.Open(path,ZipArchiveMode.Create);
        void Xml(string name,XDocument document) {using var stream=zip.CreateEntry(name,CompressionLevel.Optimal).Open();document.Save(stream);}
        XNamespace content="http://schemas.openxmlformats.org/package/2006/content-types", rel="http://schemas.openxmlformats.org/package/2006/relationships";
        Xml("[Content_Types].xml",new(new XElement(content+"Types",new XElement(content+"Default",new XAttribute("Extension","rels"),new XAttribute("ContentType","application/vnd.openxmlformats-package.relationships+xml")),new XElement(content+"Default",new XAttribute("Extension","xml"),new XAttribute("ContentType","application/xml")),new XElement(content+"Override",new XAttribute("PartName","/word/document.xml"),new XAttribute("ContentType","application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml")))));
        Xml("_rels/.rels",new(new XElement(rel+"Relationships",new XElement(rel+"Relationship",new XAttribute("Id","rId1"),new XAttribute("Type","http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"),new XAttribute("Target","word/document.xml")))));
        Xml("word/document.xml",new(new XElement(w+"document",new XAttribute(XNamespace.Xmlns+"w",w),body)));
    }
    private static void WriteRtf(string path,List<string> pages,CancellationToken ct)
    {
        using var writer=new StreamWriter(path,false,Encoding.ASCII);writer.Write("{\\rtf1\\ansi\\ansicpg1252\\uc1{\\fonttbl{\\f0 Arial;}}\\f0\\fs24 ");
        for(int i=0;i<pages.Count;i++) {ct.ThrowIfCancellationRequested();if(i>0)writer.Write("\\page ");foreach(char c in pages[i]) {if(c is '\\' or '{' or '}') writer.Write("\\"+c);else if(c=='\n')writer.Write("\\par ");else if(c=='\r')continue;else if(c=='\t')writer.Write("\\tab ");else if(c>=128)writer.Write("\\u"+unchecked((short)c)+"?");else writer.Write(c);}} writer.Write('}');
    }
}
