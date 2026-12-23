using ImageMagick;
using Fliquora.Core.Models;

namespace Fliquora.Core.Converters;
public static class ImageCrop
{
    public static (int X,int Y,uint Width,uint Height) Pixels(uint width,uint height,WheelTarget target)
    {
        if(target.CropLeft.HasValue||target.CropTop.HasValue||target.CropWidth.HasValue||target.CropHeight.HasValue)
        {
            double x=target.CropLeft??double.NaN,y=target.CropTop??double.NaN,w=target.CropWidth??double.NaN,h=target.CropHeight??double.NaN;
            if(!double.IsFinite(x)||!double.IsFinite(y)||!double.IsFinite(w)||!double.IsFinite(h)||x<0||y<0||w<=0||h<=0||x+w>1.0000001||y+h>1.0000001)
                throw new ArgumentException("Crop selection must be inside the image.");
            int px=Math.Clamp((int)Math.Round(x*width),0,(int)width-1),py=Math.Clamp((int)Math.Round(y*height),0,(int)height-1);
            return(px,py,(uint)Math.Clamp((int)Math.Round(w*width),1,(int)width-px),(uint)Math.Clamp((int)Math.Round(h*height),1,(int)height-py));
        }
        double ratio=Math.Clamp(target.CropAspect,0.1,10);
        uint cw=Math.Max(1,Math.Min(width,(uint)(height*ratio))),ch=Math.Max(1,Math.Min(height,(uint)(cw/ratio)));
        return((int)((width-cw)/2),(int)((height-ch)/2),cw,ch);
    }
    public static void Apply(MagickImage image,WheelTarget target)
    {
        var crop=Pixels(image.Width,image.Height,target);
        image.Crop(new MagickGeometry(crop.X,crop.Y,crop.Width,crop.Height));image.ResetPage();
    }
}
