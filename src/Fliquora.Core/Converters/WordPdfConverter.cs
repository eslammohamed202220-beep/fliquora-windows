using System.IO;
using System.IO.Compression;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using Fliquora.Core.Models;

namespace Fliquora.Core.Converters;

/// <summary>Office-free body-content PDF. Word's own export is preferred when available.</summary>
public sealed class WordPdfConverter : IFileConverter
{
    public bool CanHandle(string path,WheelTarget target) => Path.GetExtension(path).Equals(".docx",StringComparison.OrdinalIgnoreCase)&&!target.IsAction&&target.Id=="wordPDF"&&!OfficeConverter.WordAvailable;
    public Task<ConversionResult> ExecuteAsync(ConversionJob job,CancellationToken ct,IProgress<double>? progress)
    {
        var completion=new TaskCompletionSource<ConversionResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread=new Thread(()=>
        {
            using var output=new GeneratedOutput();
            try
            {
                ct.ThrowIfCancellationRequested(); if(!CanHandle(job.SourceFilePath,job.Target))throw new NotSupportedException("Unsupported offline Word export.");
                OfficeDocumentSafety.Validate(job.SourceFilePath);
                using var package=ZipFile.OpenRead(job.SourceFilePath); var xml=OpenXmlParts.Read(package,"word/document.xml")!;
                XNamespace w="http://schemas.openxmlformats.org/wordprocessingml/2006/main",a="http://schemas.openxmlformats.org/drawingml/2006/main",r="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
                var body=xml.Root?.Element(w+"body")??throw new InvalidDataException("Missing Word document body.");
                if(body.Descendants(w+"t").Sum(e=>e.Value.Length)>5_000_000||body.Descendants(w+"p").Count()>20000)throw new InvalidDataException("This document exceeds the offline export size limit.");
                var pageSize=body.Element(w+"sectPr")?.Element(w+"pgSz");
                double width=ReadNumber(pageSize?.Attribute(w+"w"),11906)/15,height=ReadNumber(pageSize?.Attribute(w+"h"),16838)/15;
                if(width is < 300 or > 2000||height is < 300 or > 2000)throw new InvalidDataException("Offline Word export supports ordinary document page sizes. Use Microsoft Word for this page size.");
                var document=new FlowDocument {PageWidth=width,PageHeight=height,PagePadding=new Thickness(48),ColumnWidth=width,FontFamily=new FontFamily("Arial"),FontSize=16,Background=Brushes.White,Foreground=Brushes.Black};
                var relationships=package.GetEntry("word/_rels/document.xml.rels")!=null?OpenXmlParts.Relationships(package,"word/document.xml"):new Dictionary<string,string>();
                int omittedImages=0,images=0;
                Paragraph Paragraph(XElement source)
                {
                    ct.ThrowIfCancellationRequested(); var paragraph=new Paragraph {Margin=new Thickness(0,0,0,8)};
                    string text=string.Concat(source.Descendants(w+"t").Select(t=>t.Value));
                    if(source.Element(w+"pPr")?.Element(w+"bidi")!=null||text.Count(c=>c is >= '\u0600' and <= '\u08ff')>text.Count(c=>c is >= 'A' and <= 'Z' or >= 'a' and <= 'z'))paragraph.FlowDirection=FlowDirection.RightToLeft;
                    string? align=(string?)source.Element(w+"pPr")?.Element(w+"jc")?.Attribute(w+"val");bool rtl=paragraph.FlowDirection==FlowDirection.RightToLeft;
                    paragraph.TextAlignment=align switch {"center"=>TextAlignment.Center,"right"=>rtl?TextAlignment.Left:TextAlignment.Right,"both"=>TextAlignment.Justify,"left"=>rtl?TextAlignment.Right:TextAlignment.Left,_=>TextAlignment.Left};
                    foreach(var run in source.Descendants(w+"r"))
                    {
                        foreach(var part in run.Elements())
                        {
                            if(part.Name==w+"t") {var value=new Run(part.Value); var properties=run.Element(w+"rPr");if(properties?.Element(w+"b")!=null)value.FontWeight=FontWeights.Bold;if(properties?.Element(w+"i")!=null)value.FontStyle=FontStyles.Italic;value.FontSize=Math.Clamp(ReadNumber(properties?.Element(w+"sz")?.Attribute(w+"val"),24)*2/3,8,96);paragraph.Inlines.Add(value);}
                            else if(part.Name==w+"tab")paragraph.Inlines.Add(new Run("\t"));
                            else if(part.Name==w+"br") {if((string?)part.Attribute(w+"type")=="page")paragraph.BreakPageBefore=true;else paragraph.Inlines.Add(new LineBreak());}
                        }
                    }
                    foreach(var image in source.Descendants(a+"blip"))
                    {
                        if(++images>100)throw new InvalidDataException("Offline Word export supports up to 100 embedded images.");
                        string id=(string?)image.Attribute(r+"embed")??"";
                        if(!relationships.TryGetValue(id,out string? target)||package.GetEntry(target) is not { } entry||Path.GetExtension(target).ToLowerInvariant() is not (".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif" or ".tif" or ".tiff")) {omittedImages++;continue;}
                        if(entry.Length>32*1024*1024)throw new InvalidDataException("An embedded image exceeds the 32 MB limit.");
                        using var encoded=new MemoryStream();using(var input=entry.Open())input.CopyTo(encoded); byte[] bytes=encoded.ToArray();var info=new ImageMagick.MagickImageInfo(bytes);
                        if((double)info.Width*info.Height>40_000_000)throw new InvalidDataException("An embedded image exceeds the 40-megapixel limit.");
                        using var inputImage=new MemoryStream(bytes);var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.DecodePixelWidth=(int)Math.Min(info.Width,1600);bitmap.StreamSource=inputImage;bitmap.EndInit();bitmap.Freeze();
                        double imageWidth=Math.Min(width-96,bitmap.PixelWidth*.75); var control=new System.Windows.Controls.Image {Source=bitmap,Width=imageWidth,Height=Math.Min(height-120,imageWidth*bitmap.PixelHeight/bitmap.PixelWidth),Stretch=Stretch.Uniform};
                        paragraph.Inlines.Add(new LineBreak());paragraph.Inlines.Add(new InlineUIContainer(control));
                    }
                    return paragraph;
                }
                foreach(var block in body.Elements())
                {
                    if(block.Name==w+"p")document.Blocks.Add(Paragraph(block));
                    else if(block.Name==w+"tbl")
                    {
                        var table=new Table {CellSpacing=0};var rows=new TableRowGroup();table.RowGroups.Add(rows);int count=0;
                        foreach(var sourceRow in block.Elements(w+"tr")) {if(++count>5000)throw new InvalidDataException("A table exceeds the 5,000-row limit."); var row=new TableRow();rows.Rows.Add(row);foreach(var sourceCell in sourceRow.Elements(w+"tc")){var cell=new TableCell{Padding=new Thickness(5),BorderThickness=new Thickness(.5),BorderBrush=Brushes.Gray}; foreach(var p in sourceCell.Elements(w+"p"))cell.Blocks.Add(Paragraph(p));if(cell.Blocks.Count==0)cell.Blocks.Add(new Paragraph());row.Cells.Add(cell);}} document.Blocks.Add(table);
                    }
                }
                if(document.Blocks.Count==0)throw new InvalidDataException("This Word document has no supported body content.");
                var paginator=((IDocumentPaginatorSource)document).DocumentPaginator;paginator.PageSize=new Size(width,height);paginator.ComputePageCount();
                if(paginator.PageCount is < 1 or > 500)throw new InvalidDataException("Offline Word export supports 1–500 pages.");
                using var pdf=new PdfDocument();
                for(int i=0;i<paginator.PageCount;i++)
                {
                    ct.ThrowIfCancellationRequested();using var page=paginator.GetPage(i);var bitmap=new RenderTargetBitmap((int)(width*1.5),(int)(height*1.5),144,144,PixelFormats.Pbgra32);bitmap.Render(page.Visual);
                    var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using var stream=new MemoryStream();encoder.Save(stream);stream.Position=0;using var image=XImage.FromStream(stream);var target=pdf.AddPage();target.Width=XUnit.FromPoint(width*.75);target.Height=XUnit.FromPoint(height*.75);using var graphics=XGraphics.FromPdfPage(target);graphics.DrawImage(image,0,0,width*.75,height*.75);progress?.Report(.95*(i+1)/paginator.PageCount);
                }
                string path=output.File(job.OutputDirectory??Path.GetDirectoryName(job.SourceFilePath)!,Path.GetFileNameWithoutExtension(job.SourceFilePath),"pdf");pdf.Save(path);string final=output.Commit(ct);progress?.Report(1);
                completion.TrySetResult(new(){Success=true,OutputPath=final,Message="Offline body-content PDF: basic paragraphs, tables and supported images. Page layout is rebuilt and pages are rasterized; headers, footers, fields, drawings and advanced formatting are not preserved. Install Microsoft Word for its layout export."+(omittedImages>0?$" {omittedImages} unsupported image(s) omitted.":"")});
            }
            catch(OperationCanceledException){completion.TrySetCanceled(ct);}
            catch(Exception ex){completion.TrySetResult(new(){Message="Word PDF: "+ex.Message});}
        }) {IsBackground=true};thread.SetApartmentState(ApartmentState.STA);thread.Start();return completion.Task;
    }
    private static double ReadNumber(XAttribute? attribute,double fallback) => double.TryParse(attribute?.Value,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var value)&&double.IsFinite(value)?value:fallback;
}
