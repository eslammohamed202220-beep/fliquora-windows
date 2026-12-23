using System.IO;
using ImageMagick;
using Fliquora.Core.Models;
using Fliquora.Core.Services;

namespace Fliquora.Core.Converters;

public class ImageConverter : IFileConverter
{
    static ImageConverter()
    {
        ResourceLimits.Memory = 256UL * 1024 * 1024;
        ResourceLimits.Disk = 1024UL * 1024 * 1024;
        ResourceLimits.Thread = 2;
    }

    public static MagickImage ReadImage(string path)
    {
        // Force a supported raster decoder; never dispatch a disguised document to an external delegate.
        var format = FormatFor(Path.GetExtension(path)) ?? throw new NotSupportedException("Unsupported image input.");
        return new MagickImage(path, format);
    }
    public static MagickFormat? FormatFor(string extension) => extension.TrimStart('.').ToLowerInvariant() switch
    {
        "jpg" or "jpeg" => MagickFormat.Jpeg, "png" => MagickFormat.Png,
        "webp" => MagickFormat.WebP, "avif" => MagickFormat.Avif,
        "heic" => MagickFormat.Heic, "bmp" => MagickFormat.Bmp,
        "tif" or "tiff" => MagickFormat.Tiff, "gif" => MagickFormat.Gif,
        "ico" => MagickFormat.Ico, _ => null
    };

    public bool CanHandle(string path, WheelTarget target) => FliquoraCatalog.IsSupportedImage(path) &&
        (target.IsTool ? target.Id is "compress" or "metadata" or "resize50" or "cropImage" or "editImage" or "rotateImage" or "flipImage" or "createPDF"
            : target.Id == "pdf" || (FormatFor(target.Extension) is { } format && format != MagickFormat.Heic));

    public async Task<ConversionResult> ExecuteAsync(ConversionJob job, CancellationToken ct, IProgress<double>? progress)
    {
        if (!CanHandle(job.SourceFilePath, job.Target))
            return new ConversionResult { Message = "This image operation is not supported." };
        if (job.Target.ImageWidth is <= 0 or > 20000 || job.Target.ImageHeight is <= 0 or > 20000 || (long)(job.Target.ImageWidth ?? 1) * (job.Target.ImageHeight ?? 1) > 100000000)
            return new ConversionResult { Message = "Image dimensions exceed the supported limits." };
        if (job.Target.Id is "pdf" or "createPDF")
            return await new PdfConverter().ExecuteAsync(job, ct, progress);
        return await Task.Run(() =>
        {
            using var output = new GeneratedOutput();
            try
            {
                ct.ThrowIfCancellationRequested();
                using var image = ReadImage(job.SourceFilePath);
                image.AutoOrient();
                progress?.Report(0.25);
                string extension = job.Target.IsTool ? Path.GetExtension(job.SourceFilePath).TrimStart('.') : job.Target.Extension.TrimStart('.');
                // The distributed HEIC backend decodes HEIC but does not ship a HEVC encoder.
                // Edited HEIC images are saved as PNG rather than mislabeled or unsupported HEIC.
                if (extension.Equals("heic", StringComparison.OrdinalIgnoreCase)) extension = "png";
                if (job.Target.IsTool)
                {
                    switch (job.Target.Id)
                    {
                        case "compress":
                            image.Quality = (uint)Math.Clamp(job.Target.ImageQuality, 10, 95);
                            if (extension.ToLowerInvariant() is not ("jpg" or "jpeg" or "webp" or "avif")) extension = "webp";
                            break;
                        case "metadata": image.Strip(); break;
                        case "resize50":
                            image.Resize(new MagickGeometry((uint)(job.Target.ImageWidth ?? (int)Math.Max(1, image.Width / 2)), (uint)(job.Target.ImageHeight ?? (int)Math.Max(1, image.Height / 2))) { IgnoreAspectRatio = !job.Target.KeepAspectRatio, Greater = job.Target.OnlyShrink }); break;
                        case "cropImage":
                            ImageCrop.Apply(image,job.Target);break;
                        case "editImage": image.ColorSpace = ColorSpace.Gray; break;
                        case "rotateImage": image.Rotate(90); break;
                        case "flipImage": image.Flop(); break;
                        default: throw new NotSupportedException("Unknown image tool.");
                    }
                }
                else image.Quality = (uint)Math.Clamp(job.Target.ImageQuality, 10, 95);
                var format = FormatFor(extension) ?? throw new NotSupportedException("No encoder for this format.");
                if (format is MagickFormat.Jpeg or MagickFormat.Bmp)
                {
                    image.BackgroundColor = MagickColors.White;
                    image.ColorAlpha(MagickColors.White);
                    image.HasAlpha = false;
                }
                if (format == MagickFormat.Ico) image.Resize(256, 256);
                ct.ThrowIfCancellationRequested();
                progress?.Report(0.65);
                string name = Path.GetFileNameWithoutExtension(job.SourceFilePath);
                if (job.Target.IsTool) name += " " + job.Target.Id;
                string staging = output.File(job.OutputDirectory ?? Path.GetDirectoryName(job.SourceFilePath)!, name, extension);
                using (var stream = new FileStream(staging, FileMode.CreateNew)) image.Write(stream, format);
                ct.ThrowIfCancellationRequested();
                string finalPath = output.Commit(ct);
                progress?.Report(1);
                return new ConversionResult { Success = true, OutputPath = finalPath, Message = "Image operation complete." };
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { return new ConversionResult { Message = "Image: " + ex.Message }; }
        }, ct);
    }

    public static string GenerateUniquePath(string dir, string baseName, string ext)
    {
        string extension = ext.StartsWith('.') ? ext : "." + ext;
        string candidate = Path.Combine(dir, baseName + extension);
        int suffix = 2;
        while (System.IO.File.Exists(candidate) || Directory.Exists(candidate))
            candidate = Path.Combine(dir, baseName + " " + suffix++ + extension);
        return candidate;
    }
}
