using System.IO;
using System.Windows.Media.Imaging;
using Fliquora.Core.Converters;

namespace Fliquora.Desktop.UI;
public static class ThumbnailService
{
    public static Task<BitmapSource?> LoadAsync(string path) => Task.Run<BitmapSource?>(() =>
    {
        try
        {
            byte[] bytes;
            if (PdfConverter.IsPdf(path))
            {
                using var stream = File.OpenRead(path);
                using var image = PDFtoImage.Conversion.ToImage(stream, options: new(Dpi: 36));
                using var data = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 85);
                bytes = data.ToArray();
            }
            else
            {
                using var image = ImageConverter.ReadImage(path);
                image.AutoOrient(); image.Thumbnail(128, 128);
                bytes = image.ToByteArray(ImageMagick.MagickFormat.Png);
            }
            using var memory = new MemoryStream(bytes);
            var bitmap = new BitmapImage(); bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad; bitmap.DecodePixelWidth = 128; bitmap.StreamSource = memory; bitmap.EndInit(); bitmap.Freeze();
            return bitmap;
        }
        catch { return null; }
    });
}
