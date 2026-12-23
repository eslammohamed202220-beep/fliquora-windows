using System.IO;
using ImageMagick;
using Fliquora.Core.Converters;
using Fliquora.Core.Models;
using Fliquora.Core.Services;

namespace Fliquora.Tests;

public sealed class UxWorkflowTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "FliquoraUX_" + Guid.NewGuid().ToString("N"));
    public UxWorkflowTests() => Directory.CreateDirectory(_root);
    public void Dispose() => Directory.Delete(_root, true);
    private string Source()
    {
        string path = Path.Combine(_root, "photo.png");
        using var image = new MagickImage(MagickColors.Orange, 400, 200);
        image.Write(path); return path;
    }

    [Theory]
    [InlineData("jpg")]
    [InlineData("pdf")]
    [InlineData("zip")]
    public async Task Output_Folder_Preferences_Are_Respected(string format)
    {
        string source = Source();
        var settings = new AppSettings { OutputMode = OutputFolderMode.CustomDirectory, CustomOutputDirectory = Path.Combine(_root, "output") };
        var queue = new JobQueueService(preferences: () => settings);
        var jobs = await queue.EnqueueBatchAsync(new[] { source }, new WheelTarget(format, format, format));
        var job = Assert.Single(jobs);
        Assert.Equal(JobStatus.Completed, job.Status);
        Assert.Equal(settings.CustomOutputDirectory, Path.GetDirectoryName(job.OutputPath));
        Assert.True(File.Exists(source));
    }

    [Fact]
    public async Task Changing_Output_Preferences_Applies_To_The_Next_Batch()
    {
        var settings = new AppSettings();
        var queue = new JobQueueService(preferences: () => settings);
        string source = Source();
        var first = await queue.EnqueueBatchAsync(new[] { source }, new WheelTarget("jpg", "JPG", "JPEG"));
        Assert.Equal(_root, Path.GetDirectoryName(first[0].OutputPath));
        settings.OutputMode = OutputFolderMode.CustomDirectory; settings.CustomOutputDirectory = Path.Combine(_root, "changed");
        var second = await queue.EnqueueBatchAsync(new[] { source }, new WheelTarget("jpg", "JPG", "JPEG"));
        Assert.Equal(settings.CustomOutputDirectory, Path.GetDirectoryName(second[0].OutputPath));
    }

    [Theory]
    [InlineData(true, 100, 50)]
    [InlineData(false, 100, 100)]
    public async Task Resize_Controls_Respect_Aspect_Lock(bool keepAspect, uint width, uint height)
    {
        var result = await new ImageConverter().ExecuteAsync(new ConversionJob { SourceFilePath = Source(),
            Target = new WheelTarget("resize50", "Resize", "Resize", isTool: true) { ImageWidth = 100, ImageHeight = 100, KeepAspectRatio = keepAspect } }, CancellationToken.None, null);
        Assert.True(result.Success, result.Message);
        using var image = new MagickImage(result.OutputPath);
        Assert.Equal(width, image.Width); Assert.Equal(height, image.Height);
    }

    [Fact]
    public async Task Crop_Presets_Apply_The_Selected_Aspect_Ratio()
    {
        var result = await new ImageConverter().ExecuteAsync(new ConversionJob { SourceFilePath = Source(),
            Target = new WheelTarget("cropImage", "Crop", "Crop", isTool: true) { CropAspect = 4d / 3 } }, CancellationToken.None, null);
        Assert.True(result.Success, result.Message);
        using var image = new MagickImage(result.OutputPath);
        Assert.InRange(image.Width / (double)image.Height, 1.32, 1.34);
    }

    [Fact]
    public async Task Image_Compression_Keeps_Dimensions_And_Produces_Real_Webp()
    {
        var result = await new ImageConverter().ExecuteAsync(new ConversionJob { SourceFilePath = Source(),
            Target = new WheelTarget("compress", "Compress", "Compress", isTool: true) { ImageQuality = 60 } }, CancellationToken.None, null);
        Assert.True(result.Success, result.Message);
        using var image = new MagickImage(result.OutputPath);
        Assert.Equal(MagickFormat.WebP, image.Format); Assert.Equal(400U, image.Width); Assert.Equal(200U, image.Height);
    }

    [Fact]
    public async Task A_Second_Launch_Forwards_Unicode_And_Multiple_Paths_To_The_First_Instance()
    {
        string scope = Guid.NewGuid().ToString("N");
        using var first = new SingleInstanceService(scope);
        var received = new TaskCompletionSource<string[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        Assert.True(first.Start(Array.Empty<string>(), args => received.TrySetResult(args)));
        using var second = new SingleInstanceService(scope);
        string[] files = { @"C:\pictures\holiday photo.png", @"C:\صور\صورة.png" };
        Assert.False(second.Start(files, _ => { }));
        Assert.Equal(files, await received.Task.WaitAsync(TimeSpan.FromSeconds(4)));
    }

    [Fact]
    public void Preferences_Round_Trip_Without_Leftover_Temporary_Files()
    {
        var settings = new SettingsService(_root);
        settings.Settings.Theme = "Light";
        settings.Settings.ModifierKeyConversion = "Alt";
        settings.Settings.ContextMenuEnabled = false;
        Assert.True(settings.Save(updateStartup: false));
        var loaded = new SettingsService(_root);
        Assert.Equal("Light", loaded.Settings.Theme);
        Assert.Equal("Alt", loaded.Settings.ModifierKeyConversion);
        Assert.False(loaded.Settings.ContextMenuEnabled);
        Assert.Empty(Directory.GetFiles(_root, "*.tmp"));
    }

    [Fact]
    public void Failed_Preference_Save_Restores_The_Last_Valid_State()
    {
        string blocked = Path.Combine(_root, "blocked");
        File.WriteAllText(blocked, "file, not a directory");
        var settings = new SettingsService(blocked);
        settings.Settings.Theme = "Light";
        Assert.False(settings.Save(updateStartup: false));
        Assert.Equal("Dark", settings.Settings.Theme);
        Assert.NotNull(settings.LastError);
    }

    [Fact]
    public async Task Successful_Export_Review_Warnings_Survive_Queue_And_Activity_Reload()
    {
        var queue = new JobQueueService(converters: new[] { new ReviewWarningConverter() });
        var completed = Assert.Single(await queue.EnqueueBatchAsync(new[] { Source() }, new("test", "TEST", "Test")));
        Assert.Equal(JobStatus.Completed, completed.Status);
        Assert.NotEmpty(completed.WarningMessage); Assert.Empty(completed.ErrorMessage);
        var history = new ActivityStore(Path.Combine(_root, "history"), persist: true);
        history.Record(completed);
        var reloaded = Assert.Single(new ActivityStore(Path.Combine(_root, "history"), persist: true).Snapshot());
        Assert.Equal(completed.WarningMessage, reloaded.WarningMessage); Assert.Equal(JobStatus.Completed, reloaded.Status);
    }

    private sealed class ReviewWarningConverter : IFileConverter
    {
        public bool CanHandle(string path, WheelTarget target) => true;
        public Task<ConversionResult> ExecuteAsync(ConversionJob job, CancellationToken ct, IProgress<double>? progress)
            => Task.FromResult(new ConversionResult { Success = true, OutputPath = job.SourceFilePath, Message = "Review recovered content." });
    }
}
