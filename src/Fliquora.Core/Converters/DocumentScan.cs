using System.IO;
using ImageMagick;
using PdfSharp.Pdf;
using Fliquora.Core.Models;

namespace Fliquora.Core.Converters;

/// <summary>Local document enhancement with optional perspective correction. OCR is performed by OcrService.</summary>
public static class DocumentScan
{
    public static MagickImage ReadPreview(string file)
    {
        if(!PdfConverter.IsPdf(file)){var image=ImageConverter.ReadImage(file);image.AutoOrient();return image;}
        using var document=PdfSharp.Pdf.IO.PdfReader.Open(file,PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        if(document.PageCount<1||document.Pages[0].Width.Point*document.Pages[0].Height.Point*120*120/72/72>40_000_000)throw new InvalidDataException("The PDF preview exceeds the 40-megapixel limit.");
        using var stream=File.OpenRead(file);
        using var bitmap=PDFtoImage.Conversion.ToImage(stream,page:0,options:new(Dpi:120));
        using var data=bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png,100);
        return new MagickImage(data.ToArray());
    }
    public static void Apply(MagickImage image,WheelTarget target)
    {
        if((long)image.Width*image.Height>40_000_000)throw new InvalidDataException("Document scanning supports images up to 40 megapixels.");
        if(target.ScanMode is not ("color" or "gray" or "bw"))throw new ArgumentException("Choose color, grayscale or black-and-white scanning.");
        image.AutoOrient();image.BackgroundColor=MagickColors.White;image.ColorAlpha(MagickColors.White);image.HasAlpha=false;
        if (target.ScanCorners != null) DocumentPerspective.Apply(image, target.ScanCorners);
        else if (target.ScanAutoPerspective && DocumentPerspective.Detect(image) is { } corners) DocumentPerspective.Apply(image, corners);
        if(target.CropWidth.HasValue)ImageCrop.Apply(image,target);
        if (target.ScanCleanShadows) DocumentPerspective.CleanShadows(image);
        var statistics=image.Statistics();
        bool hasContrast=new[]{PixelChannel.Red,PixelChannel.Green,PixelChannel.Blue}.Select(statistics.GetChannel).Any(channel=>channel!=null&&channel.Maximum-channel.Minimum>8);
        if(target.ScanDeskew&&hasContrast){image.VirtualPixelMethod=VirtualPixelMethod.White;image.Deskew(new Percentage(40));image.ResetPage();}
        if(target.ScanMode!="color")image.ColorSpace=ColorSpace.Gray;
        // Stretching a constant page collapses its single color to black. Keep blank paper intact.
        if(hasContrast)image.ContrastStretch(new Percentage(.5),new Percentage(.5));
        if(target.ScanMode=="bw")
        {
            if(hasContrast)image.AutoThreshold(AutoThresholdMethod.OTSU);
            else image.Threshold(new Percentage(50));
        }
        image.Strip();image.Quality=90;
    }
    public static void CropPage(PdfPage page,WheelTarget target)
    {
        double left=target.CropLeft??double.NaN,top=target.CropTop??double.NaN,width=target.CropWidth??double.NaN,height=target.CropHeight??double.NaN;
        if(!double.IsFinite(left)||!double.IsFinite(top)||!double.IsFinite(width)||!double.IsFinite(height)||left<0||top<0||width<=0||height<=0||left+width>1.0000001||top+height>1.0000001)
            throw new ArgumentException("Choose a crop inside the PDF page.");
        var media=page.MediaBox;var current=page.HasCropBox?page.CropBox:media;
        double x1=Math.Max(current.X1,media.X1),y1=Math.Max(current.Y1,media.Y1),x2=Math.Min(current.X2,media.X2),y2=Math.Min(current.Y2,media.Y2);
        if(x2<=x1||y2<=y1)throw new InvalidDataException("The PDF page has an invalid visible area.");
        int rotate=((page.Rotate%360)+360)%360;
        if(rotate%90!=0)throw new InvalidDataException("Unsupported PDF page rotation.");
        (double X,double Y) Raw(double x,double y)
        {
            var point=rotate switch{90=>(y,1-x),180=>(1-x,1-y),270=>(1-y,x),_=>(x,y)};
            return(x1+point.Item1*(x2-x1),y2-point.Item2*(y2-y1));
        }
        var corners=new[]{Raw(left,top),Raw(left+width,top),Raw(left,top+height),Raw(left+width,top+height)};
        page.CropBox=new PdfRectangle(new PdfSharp.Drawing.XPoint(corners.Min(p=>p.X),corners.Min(p=>p.Y)),new PdfSharp.Drawing.XPoint(corners.Max(p=>p.X),corners.Max(p=>p.Y)));
    }
}
