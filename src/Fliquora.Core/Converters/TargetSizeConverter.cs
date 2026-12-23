using System.Globalization;
using System.IO;
using ImageMagick;
using Fliquora.Core.Models;
using Fliquora.Core.Services;

namespace Fliquora.Core.Converters;

public sealed record TargetImagePreview(byte[] Bytes, string Extension, int Quality, long OriginalBytes);

public sealed class TargetSizeConverter : IFileConverter
{
    public static void ValidateSize(long bytes)
    {
        if (bytes is < 1024 or > 20L * 1024 * 1024 * 1024) throw new ArgumentException("Choose a target between 1 KB and 20 GB.");
    }
    public bool CanHandle(string source, WheelTarget target) => target.Id == "targetSize" && (FliquoraCatalog.IsSupportedImage(source) || MediaConverter.IsVideo(source) && MediaConverter.Available);

    public static Task<TargetImagePreview> PreviewImageAsync(string source, long maximum, int minimumQuality, CancellationToken ct, IProgress<double>? progress = null) => Task.Run(() =>
    {
        ValidateSize(maximum);
        if (minimumQuality is < 10 or > 90) throw new ArgumentException("Minimum quality must be 10–90.");
        using var image = ImageConverter.ReadImage(source); image.AutoOrient();
        if ((long)image.Width * image.Height > 40_000_000) throw new InvalidDataException("Target-size compression supports images up to 40 megapixels.");
        string extension = Path.GetExtension(source).TrimStart('.').ToLowerInvariant();
        if (extension is not ("jpg" or "jpeg" or "webp" or "avif")) extension = "webp";
        image.Strip();
        byte[] Encode(int quality)
        {
            ct.ThrowIfCancellationRequested(); image.Quality = (uint)quality;
            return image.ToByteArray(ImageConverter.FormatFor(extension)!.Value);
        }
        byte[] smallest = Encode(minimumQuality);
        if (smallest.LongLength > maximum) throw new InvalidOperationException($"The target cannot be met at minimum quality {minimumQuality} without resizing. Increase the target, lower the quality floor, or resize first. Smallest result: {smallest.LongLength / 1024d:0.#} KB.");
        byte[] best = smallest; int bestQuality = minimumQuality, low = minimumQuality + 1, high = 95, attempt = 0;
        // Bounded search; every accepted result is checked against actual encoded bytes.
        while (low <= high)
        {
            int quality = (low + high) / 2; byte[] candidate = Encode(quality);
            if (candidate.LongLength <= maximum) { best = candidate; bestQuality = quality; low = quality + 1; } else high = quality - 1;
            progress?.Report(Math.Min(.85, ++attempt / 8d));
        }
        ct.ThrowIfCancellationRequested();
        return new TargetImagePreview(best, extension, bestQuality, new FileInfo(source).Length);
    }, ct);

    public async Task<ConversionResult> ExecuteAsync(ConversionJob job, CancellationToken ct, IProgress<double>? progress)
    {
        using var output = new GeneratedOutput();
        try
        {
            if (!CanHandle(job.SourceFilePath, job.Target)) throw new NotSupportedException("Choose an image or supported video for target-size compression.");
            ValidateSize(job.Target.TargetSizeBytes);
            string directory = job.OutputDirectory ?? Path.GetDirectoryName(job.SourceFilePath)!;
            string name = Path.GetFileNameWithoutExtension(job.SourceFilePath) + " Smaller";
            string staging; string message;
            if (FliquoraCatalog.IsSupportedImage(job.SourceFilePath))
            {
                var preview = await PreviewImageAsync(job.SourceFilePath, job.Target.TargetSizeBytes, job.Target.MinimumQuality, ct, progress);
                staging = output.File(directory, name, preview.Extension);
                await File.WriteAllBytesAsync(staging, preview.Bytes, ct);
                message = $"Quality {preview.Quality} · {preview.OriginalBytes / 1024d:0.#} KB → {preview.Bytes.Length / 1024d:0.#} KB. Metadata removed; first frame only.";
            }
            else
            {
                staging = output.File(directory, name, "mp4");
                await EncodeVideo(job, staging, ct, progress);
                message = $"MP4 · {new FileInfo(staging).Length / 1048576d:0.##} MB. Re-encoded; metadata removed.";
            }
            ct.ThrowIfCancellationRequested();
            if (new FileInfo(staging).Length > job.Target.TargetSizeBytes) throw new InvalidDataException("The encoder exceeded the target. No output was published.");
            string path = output.Commit(ct); progress?.Report(1);
            return new ConversionResult { Success = true, OutputPath = path, Message = message };
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { return new ConversionResult { Message = "Target size: " + ex.Message }; }
    }
    private static async Task EncodeVideo(ConversionJob job, string staging, CancellationToken ct, IProgress<double>? progress)
    {
        var info = await MediaConverter.ProbeAsync(job.SourceFilePath, ct);
        if (!info.HasVideo || !double.IsFinite(info.Duration) || info.Duration <= 0) throw new InvalidDataException("A readable video duration is required.");
        double budget = job.Target.TargetSizeBytes * 8d * .92 / info.Duration;
        int audio = info.HasAudio ? 64000 : 0;
        int bitrate = (int)Math.Min(200_000_000, budget - audio);
        if (bitrate < 32000) throw new ArgumentException("This target is too small for the duration. Choose a larger size or trim the video first.");
        using var temporary = new ProcessingWorkspace();
        string log = Path.Combine(temporary.Path, "pass");
        for (int attempt = 0; attempt < 2; attempt++)
        {
            for (int pass = 1; pass <= 2; pass++)
            {
                ct.ThrowIfCancellationRequested();
                var args = new List<string> { "-hide_banner", "-nostdin", "-v", "error", "-y", "-protocol_whitelist", "file,pipe", "-f", MediaConverter.InputFormat(job.SourceFilePath), "-i", job.SourceFilePath, "-map", "0:v:0", "-map_metadata", "-1", "-map_chapters", "-1", "-vf", $"scale=-2:'trunc(min({Math.Clamp(job.Target.VideoMaxHeight, 144, 2160)},ih)/2)*2',pad=ceil(iw/2)*2:ceil(ih/2)*2", "-c:v", "libx264", "-b:v", bitrate.ToString(CultureInfo.InvariantCulture), "-preset", "fast", "-pix_fmt", "yuv420p", "-pass", pass.ToString(), "-passlogfile", log, "-threads", "2" };
                if (pass == 1) args.AddRange(new[] { "-an", "-f", "null" });
                else
                {
                    if (info.HasAudio) args.AddRange(new[] { "-map", "0:a:0", "-c:a", "aac", "-b:a", "64k" }); else args.Add("-an");
                    args.AddRange(new[] { "-movflags", "+faststart" });
                }
                args.AddRange(new[] { "-progress", "pipe:1", "-nostats", pass == 1 ? "NUL" : staging });
                int currentPass = pass;
                var result = await LocalProcess.RunAsync(MediaConverter.GetFFmpegPath()!, args, ct, TimeSpan.FromHours(12), line =>
                {
                    if (line.StartsWith("out_time_us=") && double.TryParse(line.AsSpan(12), NumberStyles.Float, CultureInfo.InvariantCulture, out double us)) progress?.Report(Math.Min(.98, (attempt * 2 + currentPass - 1 + Math.Clamp(us / 1000000 / info.Duration, 0, 1)) / 4));
                });
                if (result.ExitCode != 0) throw new InvalidDataException("FFmpeg: " + result.Error);
            }
            long size = new FileInfo(staging).Length;
            if (size > 0 && size <= job.Target.TargetSizeBytes) { var decoded = await MediaConverter.ProbeAsync(staging, ct); if (!decoded.HasVideo || decoded.Duration < info.Duration * .95) throw new InvalidDataException("The compressed video could not be validated."); return; }
            bitrate = (int)(bitrate * (job.Target.TargetSizeBytes / (double)Math.Max(1, size)) * .85);
            if (bitrate < 32000) break;
        }
        throw new InvalidOperationException("The requested size cannot be reached safely. Increase the target or reduce resolution/duration.");
    }
}
