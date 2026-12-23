using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml;
using System.Xml.Linq;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using Fliquora.Core.Models;

namespace Fliquora.Core.Converters;

/// <summary>Offline XLSX values export. No formulas, macros or Office code are executed.</summary>
public sealed class SpreadsheetConverter : IFileConverter
{
    private static readonly XNamespace SheetNs="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace RelationshipNs="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    public bool CanHandle(string source,WheelTarget target)=>Path.GetExtension(source).Equals(".xlsx",StringComparison.OrdinalIgnoreCase)&&target.Id=="pdf";
    public async Task<ConversionResult> ExecuteAsync(ConversionJob job,CancellationToken ct,IProgress<double>? progress)
    {
        if(!CanHandle(job.SourceFilePath,job.Target))return new(){Message="Unsupported spreadsheet export."};
        var completion=new TaskCompletionSource<ConversionResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread=new Thread(()=>
        {
            using var output=new GeneratedOutput();
            try
            {
                ct.ThrowIfCancellationRequested();OfficeConverter.ValidateDocument(job.SourceFilePath);
                using var zip=ZipFile.OpenRead(job.SourceFilePath);
                var strings=Read(zip,"xl/sharedStrings.xml",false)?.Descendants(SheetNs+"si").Select(e=>string.Concat(e.Descendants(SheetNs+"t").Select(t=>t.Value))).ToArray()??Array.Empty<string>();
                var workbook=Read(zip,"xl/workbook.xml")!;
                var relations=Read(zip,"xl/_rels/workbook.xml.rels")!.Root!.Elements().ToDictionary(e=>(string)e.Attribute("Id")!,e=>(string)e.Attribute("Target")!);
                var sheets=workbook.Descendants(SheetNs+"sheet").Where(s=>(string?)s.Attribute("state") is not ("hidden" or "veryHidden")).ToArray();
                if(sheets.Length==0||sheets.Length>100)throw new InvalidDataException("Data PDF supports 1–100 visible worksheets.");
                using var pdf=new PdfDocument();pdf.Info.Title=Path.GetFileNameWithoutExtension(job.SourceFilePath)+" — data export";
                for(int index=0;index<sheets.Length;index++)
                {
                    ct.ThrowIfCancellationRequested();var sheet=sheets[index];string id=(string)sheet.Attribute(RelationshipNs+"id")!;
                    if(!relations.TryGetValue(id,out var target))throw new InvalidDataException("Missing worksheet relationship.");
                    string entry=target.StartsWith('/')?target.TrimStart('/') : "xl/"+target;
                    entry=entry.Replace('\\','/');
                    if(entry.Contains(".."))throw new InvalidDataException("Unsupported worksheet path.");
                    var xml=Read(zip,entry)!;
                    var rows=xml.Descendants(SheetNs+"sheetData").Elements(SheetNs+"row").ToArray();
                    if(rows.Length>2000)throw new InvalidDataException("Data PDF supports up to 2,000 populated rows per worksheet. Use CSV for larger tables.");
                    var values=new List<SortedDictionary<int,string>>();int columns=1;
                    foreach(var row in rows)
                    {
                        ct.ThrowIfCancellationRequested();var cells=new SortedDictionary<int,string>();int sequential=0;
                        foreach(var cell in row.Elements(SheetNs+"c"))
                        {
                            string reference=(string?)cell.Attribute("r")??"";int column=Column(reference,sequential);sequential=column+1;
                            if(column>=20)throw new InvalidDataException("Data PDF supports up to 20 columns. Use CSV for wider tables.");
                            string type=(string?)cell.Attribute("t")??"";
                            string value=cell.Element(SheetNs+"v")?.Value??"";
                            if(type=="s")value=int.TryParse(value,out int stringIndex)&&stringIndex>=0&&stringIndex<strings.Length?strings[stringIndex]:"";
                            else if(type=="inlineStr")value=string.Concat(cell.Descendants(SheetNs+"t").Select(t=>t.Value));
                            else if(type=="b")value=value=="1"?"TRUE":"FALSE";
                            if(cell.Element(SheetNs+"f")!=null&&value.Length==0)value="[formula needs recalculation]";
                            if(value.Length>2000)throw new InvalidDataException("A cell exceeds the 2,000-character Data PDF limit.");
                            cells[column]=value;columns=Math.Max(columns,column+1);
                        }
                        values.Add(cells);
                    }
                    RenderSheet(pdf,(string?)sheet.Attribute("name")??"Sheet",values,columns,ct);
                    progress?.Report(.95*(index+1)/sheets.Length);
                }
                string stage=output.File(job.OutputDirectory??Path.GetDirectoryName(job.SourceFilePath)!,Path.GetFileNameWithoutExtension(job.SourceFilePath)+" Data","pdf");
                pdf.Save(stage);string final=output.Commit(ct);progress?.Report(1);completion.TrySetResult(new(){Success=true,OutputPath=final});
            }
            catch(OperationCanceledException){completion.TrySetCanceled(ct);}
            catch(Exception ex){completion.TrySetResult(new(){Message="Spreadsheet: "+ex.Message});}
        }){IsBackground=true};
        thread.SetApartmentState(ApartmentState.STA);thread.Start();return await completion.Task;
    }
    private static XDocument? Read(ZipArchive zip,string name,bool required=true)
    {
        var entry=zip.GetEntry(name);if(entry==null){if(required)throw new InvalidDataException("Missing workbook part: "+name);return null;}
        using var stream=entry.Open();using var reader=XmlReader.Create(stream,new(){DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=32*1024*1024});return XDocument.Load(reader);
    }
    private static int Column(string reference,int fallback)
    {
        int result=0;foreach(char c in reference){if(c<'A'||c>'Z')break;result=checked(result*26+c-'A'+1);}return result==0?fallback:result-1;
    }
    private static void RenderSheet(PdfDocument pdf,string name,List<SortedDictionary<int,string>> rows,int columns,CancellationToken ct)
    {
        const double width=1122,height=794;
        var document=new FlowDocument{PageWidth=width,PageHeight=height,PagePadding=new Thickness(36),ColumnWidth=width,FontFamily=new FontFamily("Segoe UI"),FontSize=12,Background=Brushes.White,Foreground=Brushes.Black};
        document.Blocks.Add(new Paragraph(new Run(name)){FontSize=23,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,8)});
        document.Blocks.Add(new Paragraph(new Run("DATA EXPORT · Values only. Charts, original formatting and print layout are not included. Numeric/date values use stored workbook values.")){FontSize=10,Foreground=Brushes.DimGray,Margin=new Thickness(0,0,0,18)});
        var table=new Table{CellSpacing=0};for(int i=0;i<columns;i++)table.Columns.Add(new TableColumn{Width=new GridLength((width-72)/columns)});
        var group=new TableRowGroup();table.RowGroups.Add(group);table.BreakPageBefore=false;document.Blocks.Add(table);
        if(rows.Count==0)document.Blocks.Add(new Paragraph(new Run("This worksheet has no populated cells.")));
        for(int i=0;i<rows.Count;i++)
        {
            ct.ThrowIfCancellationRequested();var row=new TableRow();group.Rows.Add(row);
            for(int column=0;column<columns;column++)
            {
                var cell=new TableCell(new Paragraph(new Run(rows[i].GetValueOrDefault(column,""))){Margin=new Thickness(0)}){Padding=new Thickness(7),BorderThickness=new Thickness(.5),BorderBrush=Brushes.LightGray};
                if(i==0){cell.Background=new SolidColorBrush(Color.FromRgb(225,243,239));cell.FontWeight=FontWeights.SemiBold;}
                row.Cells.Add(cell);
            }
        }
        var paginator=((IDocumentPaginatorSource)document).DocumentPaginator;paginator.PageSize=new Size(width,height);paginator.ComputePageCount();
        if(pdf.PageCount+paginator.PageCount>500)throw new InvalidDataException("Data PDF exceeds the 500-page export limit.");
        for(int i=0;i<paginator.PageCount;i++)
        {
            ct.ThrowIfCancellationRequested();using var rendered=paginator.GetPage(i);
            var bitmap=new RenderTargetBitmap((int)(width*1.5),(int)(height*1.5),144,144,PixelFormats.Pbgra32);bitmap.Render(rendered.Visual);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using var stream=new MemoryStream();encoder.Save(stream);stream.Position=0;
            var page=pdf.AddPage();page.Width=XUnit.FromPoint(width*.75);page.Height=XUnit.FromPoint(height*.75);
            using var image=XImage.FromStream(stream);using var drawing=XGraphics.FromPdfPage(page);drawing.DrawImage(image,0,0,page.Width.Point,page.Height.Point);
        }
    }
}
