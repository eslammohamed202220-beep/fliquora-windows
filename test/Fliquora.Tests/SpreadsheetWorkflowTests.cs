using System.IO;
using PdfSharp.Pdf.IO;
using Fliquora.Core.Converters;
using Fliquora.Core.Models;
using Fliquora.Core.Services;

namespace Fliquora.Tests;
public sealed class SpreadsheetWorkflowTests
{
    [Fact]
    public async Task Workbook_Data_Pdf_Is_Rendered_Without_Office_And_Preserves_Source()
    {
        string root=Path.Combine(Path.GetTempPath(),"FliquoraSheetPdf_"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        try
        {
            string source=Path.Combine(root,"sample.xlsx");File.Copy(Path.Combine(AppContext.BaseDirectory,"Fixtures","sample.xlsx"),source);byte[] original=File.ReadAllBytes(source);
            var job=Assert.Single(await new JobQueueService().EnqueueBatchAsync(new[]{source},new("pdf","DATA PDF","Data PDF")));
            Assert.Equal(JobStatus.Completed,job.Status);Assert.Equal(original,File.ReadAllBytes(source));
            using var pdf=PdfReader.Open(job.OutputPath,PdfDocumentOpenMode.Import);Assert.Equal(2,pdf.PageCount);
            using var file=File.OpenRead(job.OutputPath);using var bitmap=PDFtoImage.Conversion.ToImage(file,page:0,options:new(Dpi:72));
            Assert.True(bitmap.Width>800);int nonwhite=0;
            for(int y=10;y<200;y+=2)for(int x=10;x<bitmap.Width-10;x+=2){var pixel=bitmap.GetPixel(x,y);if(pixel.Red<220||pixel.Green<220||pixel.Blue<220)nonwhite++;}
            Assert.True(nonwhite>200,"The exported PDF must contain rendered table content.");
            Assert.Contains(FliquoraCatalog.GetTargets(new[]{source},WheelType.Conversions),t=>t.Title=="DATA PDF");
            Assert.False(new OfficeConverter().CanHandle(source,new("pdf","PDF","PDF")));
        }
        finally{Directory.Delete(root,true);}
    }
}
