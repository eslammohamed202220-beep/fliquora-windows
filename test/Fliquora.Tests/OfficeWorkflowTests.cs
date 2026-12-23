using System.IO;
using ImageMagick;
using PdfSharp.Pdf.IO;
using Fliquora.Core.Converters;
using Fliquora.Core.Models;

namespace Fliquora.Tests;
public sealed class OfficeTheoryAttribute : TheoryAttribute
{
    public OfficeTheoryAttribute(string kind)
    {
        if(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("FLIQUORA_DESKTOP_EXE")))Skip="Set FLIQUORA_DESKTOP_EXE to the built desktop executable.";
        else if(kind switch {"excel"=>!OfficeConverter.ExcelAvailable,"word"=>!OfficeConverter.WordAvailable,_=>!OfficeConverter.PowerPointAvailable})Skip="Corresponding Microsoft Office automation server is not registered (WPS aliases are unsupported).";
    }
}
public sealed class OfficeWorkflowTests
{
    [OfficeTheory("excel")]
    [InlineData("officePDF")]
    public async Task Excel_Exports_All_Sheets_Without_Changing_Workbook(string format)=>await Export("xlsx",format);
    [OfficeTheory("powerpoint")]
    [InlineData("pdf")][InlineData("slidesPNG")][InlineData("slidesJPG")][InlineData("notesPDF")][InlineData("handoutPDF")]
    public async Task PowerPoint_Exports_Real_Pages_And_Slide_Images(string format)=>await Export("pptx",format);
    private static async Task Export(string extension,string format)
    {
        string directory=Path.Combine(Path.GetTempPath(),"FliquoraOfficeTest_"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(directory);
        try
        {
            string source=Path.Combine(directory,"sample."+extension);File.Copy(Path.Combine(AppContext.BaseDirectory,"Fixtures","sample."+extension),source);
            byte[] original=File.ReadAllBytes(source);
            var result=await new OfficeConverter().ExecuteAsync(new(){SourceFilePath=source,Target=new(format,format,format)},default,null);
            Assert.True(result.Success,result.Message);Assert.Equal(original,File.ReadAllBytes(source));
            if(format is "pdf" or "officePDF" or "notesPDF" or "handoutPDF"){using var pdf=PdfReader.Open(result.OutputPath,PdfDocumentOpenMode.Import);Assert.Equal(format=="handoutPDF"?1:2,pdf.PageCount);}
            else
            {
                var files=Directory.GetFiles(result.OutputPath);Assert.Equal(2,files.Length);
                if(format=="sheetsCSV")Assert.Contains(files,file=>File.ReadAllText(file).Contains("42"));
                else foreach(string file in files){using var image=new MagickImage(file);Assert.Equal(1920u,image.Width);Assert.True(image.Height>500);}
            }
        }
        finally{Directory.Delete(directory,true);}
    }
}
