using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Fliquora.Core.Converters;
using Fliquora.Core.Models;
using Xunit;

namespace Fliquora.Tests;

public class ConversionTests : IDisposable
{
    private readonly string _testDir;

    public ConversionTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), "FliquoraTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_testDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_testDir))
            {
                Directory.Delete(_testDir, true);
            }
        }
        catch { }
    }

    private string CreateTestImage(string name, int width = 200, int height = 150)
    {
        string path = Path.Combine(_testDir, name);
        var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(Brushes.DarkOrange, null, new Rect(0, 0, width, height));
            dc.DrawEllipse(Brushes.White, null, new Point(width / 2.0, height / 2.0), 30, 30);
        }
        rtb.Render(dv);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.OpenWrite(path);
        encoder.Save(fs);

        return path;
    }

    [Fact]
    public async Task ImageConverter_Converts_Png_To_Jpg()
    {
        string inputPath = CreateTestImage("sample.png");
        var converter = new ImageConverter();
        var job = new ConversionJob
        {
            SourceFilePath = inputPath,
            Target = new WheelTarget("jpg", "JPG", "Convert to JPG", ext: "jpg")
        };

        var result = await converter.ExecuteAsync(job, CancellationToken.None, null);

        Assert.True(result.Success);
        Assert.True(File.Exists(result.OutputPath));
        Assert.EndsWith(".jpg", result.OutputPath, StringComparison.OrdinalIgnoreCase);
        Assert.True(new FileInfo(result.OutputPath).Length > 0);
        Assert.Equal(new byte[] { 0xff, 0xd8 }, File.ReadAllBytes(result.OutputPath)[..2]);
        Assert.True(File.Exists(inputPath));
    }

    [Fact]
    public async Task ImageConverter_Converts_Png_To_Pdf()
    {
        string inputPath = CreateTestImage("sample.png");
        var converter = new ImageConverter();
        var job = new ConversionJob
        {
            SourceFilePath = inputPath,
            Target = new WheelTarget("pdf", "PDF", "Convert to PDF", ext: "pdf")
        };

        var result = await converter.ExecuteAsync(job, CancellationToken.None, null);

        Assert.True(result.Success);
        Assert.True(File.Exists(result.OutputPath));
        Assert.EndsWith(".pdf", result.OutputPath, StringComparison.OrdinalIgnoreCase);

        // Verify PDF magic header
        byte[] bytes = File.ReadAllBytes(result.OutputPath);
        string header = System.Text.Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 8));
        Assert.StartsWith("%PDF-", header);
    }

    [Fact]
    public async Task ImageConverter_Executes_Resize50()
    {
        string inputPath = CreateTestImage("sample.png", 200, 150);
        var converter = new ImageConverter();
        var job = new ConversionJob
        {
            SourceFilePath = inputPath,
            Target = new WheelTarget("resize50", "SCALE 50%", "Resize 50%", isTool: true)
        };

        var result = await converter.ExecuteAsync(job, CancellationToken.None, null);

        Assert.True(result.Success);
        Assert.True(File.Exists(result.OutputPath));

        // Read dimensions of output image
        using var fs = File.OpenRead(result.OutputPath);
        var decoder = BitmapDecoder.Create(fs, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        Assert.Equal(100, decoder.Frames[0].PixelWidth);
        Assert.Equal(75, decoder.Frames[0].PixelHeight);
    }

    [Fact]
    public async Task Unsupported_Image_Output_Is_Rejected_Without_Creating_File()
    {
        string inputPath = CreateTestImage("unsupported.png");
        var result = await new ImageConverter().ExecuteAsync(new ConversionJob
        {
            SourceFilePath = inputPath,
            Target = new WheelTarget("unknown", "UNKNOWN", "Unsupported")
        }, CancellationToken.None, null);
        Assert.False(result.Success);
        Assert.False(File.Exists(Path.Combine(_testDir, "unsupported.webp")));
    }

    [Theory]
    [InlineData("bmp", 0x42, 0x4d)]
    [InlineData("gif", 0x47, 0x49)]
    [InlineData("tiff", 0x49, 0x49)]
    public async Task Image_Tool_Preserves_The_Actual_Output_Format(string extension, int first, int second)
    {
        string inputPath = CreateTestImage("format.png");
        var converter = new ImageConverter();
        var conversion = await converter.ExecuteAsync(new ConversionJob
        {
            SourceFilePath = inputPath, Target = new WheelTarget(extension, extension, extension)
        }, CancellationToken.None, null);
        Assert.True(conversion.Success, conversion.Message);
        var edited = await converter.ExecuteAsync(new ConversionJob
        {
            SourceFilePath = conversion.OutputPath,
            Target = new WheelTarget("resize50", "50%", "Resize", isTool: true)
        }, CancellationToken.None, null);
        Assert.True(edited.Success, edited.Message);
        byte[] bytes = File.ReadAllBytes(edited.OutputPath);
        Assert.Equal(first, bytes[0]);
        Assert.Equal(second, bytes[1]);
    }

    [Fact]
    public async Task Queue_Reports_Failure_For_Unsupported_Conversion()
    {
        string inputPath = CreateTestImage("queue.png");
        var queue = new Fliquora.Core.Services.JobQueueService(1);
        var jobs = await queue.EnqueueBatchAsync(new[] { inputPath }, new WheelTarget("unknown", "UNKNOWN", "Unsupported"));
        Assert.Equal(JobStatus.Failed, Assert.Single(jobs).Status);
    }

    [Fact]
    public async Task Queue_Cancellation_Also_Terminates_Jobs_Waiting_For_A_Slot()
    {
        string inputPath = CreateTestImage("cancel.png");
        var queue = new Fliquora.Core.Services.JobQueueService(1);
        queue.JobStarted += _ => queue.CancelAll();
        var jobs = await queue.EnqueueBatchAsync(new[] { inputPath, inputPath, inputPath }, new WheelTarget("jpg", "JPG", "JPEG"));
        Assert.Equal(3, jobs.Count);
        Assert.All(jobs, job => Assert.Equal(JobStatus.Cancelled, job.Status));
    }

    [Fact]
    public async Task ArchiveConverter_Zips_And_Extracts()
    {
        string inputPath = CreateTestImage("doc.png");
        var converter = new ArchiveConverter();

        // 1. Create ZIP
        var zipJob = new ConversionJob
        {
            SourceFilePath = inputPath,
            Target = new WheelTarget("zip", "ZIP", "Convert to ZIP", ext: "zip")
        };

        var zipResult = await converter.ExecuteAsync(zipJob, CancellationToken.None, null);
        Assert.True(zipResult.Success);
        Assert.True(File.Exists(zipResult.OutputPath));

        // 2. Extract ZIP
        var extractJob = new ConversionJob
        {
            SourceFilePath = zipResult.OutputPath,
            Target = new WheelTarget("extract", "EXTRACT", "Extract Archive", isTool: true)
        };

        var extractResult = await converter.ExecuteAsync(extractJob, CancellationToken.None, null);
        Assert.True(extractResult.Success);
        Assert.True(Directory.Exists(extractResult.OutputPath));
        Assert.True(File.Exists(Path.Combine(extractResult.OutputPath, "doc.png")));
    }
}
