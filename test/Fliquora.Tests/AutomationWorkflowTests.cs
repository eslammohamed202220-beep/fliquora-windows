using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ImageMagick;
using ImageMagick.Drawing;
using Fliquora.Core.Converters;
using Fliquora.Core.Models;
using Fliquora.Core.Services;

namespace Fliquora.Tests;

public sealed class AutomationWorkflowTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "FliquoraAutomation_" + Guid.NewGuid().ToString("N"));
    public AutomationWorkflowTests() => Directory.CreateDirectory(_root);
    public void Dispose() { for (int i = 0; ; i++) try { Directory.Delete(_root, true); return; } catch (IOException) when (i < 20) { Thread.Sleep(100); } }
    private string Image(string name, uint width = 480, uint height = 320)
    {
        string path = Path.Combine(_root, name);
        using var image = new MagickImage(MagickColors.White, width, height);
        image.Draw(new Drawables().FillColor(MagickColors.DarkSlateBlue).Rectangle(40, 40, width - 30, height - 40));
        image.Write(path); return path;
    }
    private static WheelTarget Target(RecipeDefinition recipe) => new("recipe:" + recipe.Id, recipe.Name, recipe.Name, isTool: true) { Recipe = recipe };
    [Fact]
    public async Task Five_Step_Recipe_Produces_One_Zip_With_Resized_Renamed_Webp_And_Preserves_Originals()
    {
        var files = new[] { Image("one.png"), Image("two.jpg") }; var hashes = files.Select(f => SHA256.HashData(File.ReadAllBytes(f))).ToArray();
        var recipe = new RecipeDefinition { Name = "Client delivery", Steps = new() { new() { Kind = RecipeStepKind.ResizeImage, Width = 160, Height = 160 }, new() { Kind = RecipeStepKind.ConvertImage, Format = "webp" }, new() { Kind = RecipeStepKind.RemoveMetadata }, new() { Kind = RecipeStepKind.Rename, NamePattern = "Client-{index}" }, new() { Kind = RecipeStepKind.Zip } } };
        var jobs = await new JobQueueService().EnqueueBatchAsync(files, Target(recipe)); var job = Assert.Single(jobs);
        Assert.Equal(JobStatus.Completed, job.Status); Assert.True(Directory.Exists(job.OutputPath));
        string zipPath = Assert.Single(Directory.GetFiles(job.OutputPath)); using var archive = ZipFile.OpenRead(zipPath);
        Assert.Equal(new[] { "Client-001.webp", "Client-002.webp" }, archive.Entries.Select(e => e.Name));
        foreach (var entry in archive.Entries) { using var stream = entry.Open(); using var image = new MagickImage(stream); Assert.Equal(MagickFormat.WebP, image.Format); Assert.Equal(160u, image.Width); Assert.InRange(image.Height, 105u, 108u); Assert.Empty(image.ProfileNames); }
        for (int i = 0; i < files.Length; i++) Assert.Equal(hashes[i], SHA256.HashData(File.ReadAllBytes(files[i])));
        Assert.DoesNotContain(Directory.GetFileSystemEntries(_root), p => Path.GetFileName(p).StartsWith('.'));
    }
    [Fact]
    public async Task Impossible_Recipe_Leaves_No_Partial_Results_And_Retry_Retains_Recipe_Snapshot()
    {
        string file = Image("source.png"); var recipe = new RecipeDefinition { Name = "Impossible", Steps = new() { new() { Kind = RecipeStepKind.Rename }, new() { Kind = RecipeStepKind.TargetSize, TargetBytes = 1024 } } };
        // A large noise image is not representable below 1 KB at the quality floor.
        using (var image = new MagickImage(MagickColors.White, 700, 700)) { image.AddNoise(NoiseType.Random); image.Write(file); }
        var queue = new JobQueueService(); var first = Assert.Single(await queue.EnqueueBatchAsync(new[] { file }, Target(recipe)));
        Assert.Equal(JobStatus.Failed, first.Status); Assert.Contains("cannot be met", first.ErrorMessage); Assert.Single(Directory.GetFiles(_root)); Assert.Empty(Directory.GetDirectories(_root));
        recipe.Name = "Changed after run"; recipe.Steps.Clear();
        var retry = Assert.Single(await queue.RetryAsync(first)); Assert.Equal("Impossible", retry.Target.Recipe!.Name); Assert.Equal(2, retry.Target.Recipe.Steps.Count); Assert.Equal(JobStatus.Failed, retry.Status);
    }
    [Fact]
    public async Task Cancelled_Recipe_Publishes_Nothing()
    {
        string file = Image("source.png"); var recipe = new RecipeDefinition { Steps = new() { new() { Kind = RecipeStepKind.ConvertImage } } };
        using var cancel = new CancellationTokenSource(); cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new RecipeConverter().ExecuteAsync(new() { SourceFilePath = file, Target = Target(recipe) }, cancel.Token, null));
        Assert.Single(Directory.GetFiles(_root)); Assert.Empty(Directory.GetDirectories(_root));
    }
    [Theory]
    [InlineData("../escape")][InlineData("C:\\outside")][InlineData("{unknown}")][InlineData("CON")][InlineData("name.")]
    public void Rename_Rejects_Paths_Reserved_Names_And_Unknown_Tokens(string pattern) => Assert.Throws<ArgumentException>(() => RecipeCapabilities.Rename("source", pattern, 1));
    [Fact]
    public void Recipe_Capabilities_Validate_Intermediate_Types_And_Wheel_Favorites()
    {
        var recipe = new RecipeDefinition { Steps = new() { new() { Kind = RecipeStepKind.ImagesToPdf }, new() { Kind = RecipeStepKind.ResizeImage } } };
        Assert.False(RecipeCapabilities.Supports(recipe, new[] { "photo.jpg" }));
        recipe.Steps = new() { new() { Kind = RecipeStepKind.ConvertImage } }; Assert.True(RecipeCapabilities.Supports(recipe, new[] { "photo.jpg", "other.png" })); Assert.False(RecipeCapabilities.Supports(recipe, new[] { "video.mp4" }));
        var settings = new AutomationSettings { Recipes = new() { recipe } }; var targets = FliquoraCatalog.GetTargets(new[] { "photo.jpg" }, WheelType.Tools);
        settings.Wheels[WheelType.Tools] = new() { Hidden = new() { "compress" }, Order = new() { "zip", "recipe:" + recipe.Id } };
        var customized = RecipeCapabilities.Customize(targets, WheelType.Tools, settings, new[] { "photo.jpg" });
        Assert.Equal("zip", customized[0].Id); Assert.Equal("recipe:" + recipe.Id, customized[1].Id); Assert.DoesNotContain(customized, t => t.Id == "compress"); Assert.Contains(customized, t => t.Id == "targetSize");
    }
    [Fact]
    public void Store_Roundtrips_And_Rejects_Invalid_Save_Without_Overwriting()
    {
        var store = new AutomationStore(_root); var settings = new AutomationSettings { Recipes = new() { new() { Name = "My recipe", Steps = new() { new() { Kind = RecipeStepKind.ConvertImage } } } } };
        store.Save(settings); string json = File.ReadAllText(store.FilePath); Assert.Single(new AutomationStore(_root).Settings.Recipes);
        settings.Recipes[0].Steps.Clear(); Assert.Throws<ArgumentException>(() => store.Save(settings)); Assert.Equal(json, File.ReadAllText(store.FilePath));
        File.WriteAllText(store.FilePath, "broken JSON"); var corrupt = new AutomationStore(_root); Assert.NotNull(corrupt.LoadError); Assert.Equal("broken JSON", File.ReadAllText(store.FilePath));
    }
    [Fact]
    public async Task Target_Image_Is_Actually_Under_Limit_And_Decodable()
    {
        string source = Image("large.png", 800, 600);
        using (var image = new MagickImage(source)) { image.AddNoise(NoiseType.Gaussian); image.Write(source); }
        const long limit = 60 * 1024;
        var result = await new TargetSizeConverter().ExecuteAsync(new() { SourceFilePath = source, Target = new("targetSize", "Size", "Size", isTool: true) { TargetSizeBytes = limit, MinimumQuality = 10 } }, default, null);
        Assert.True(result.Success, result.Message); Assert.InRange(new FileInfo(result.OutputPath).Length, 1, limit);
        using var output = new MagickImage(result.OutputPath); Assert.Equal(800u, output.Width); Assert.Equal(600u, output.Height); Assert.Equal(MagickFormat.WebP, output.Format);
    }
    [Fact]
    public async Task Target_Video_Uses_Real_Two_Pass_Encoding_And_Meets_Byte_Limit()
    {
        string source = Path.Combine(_root, "source.mp4"); var generated = await LocalProcess.RunAsync(MediaConverter.GetFFmpegPath()!, new[] { "-v", "error", "-f", "lavfi", "-i", "testsrc2=size=320x240:rate=15", "-f", "lavfi", "-i", "sine=frequency=440", "-t", "3", "-c:v", "libx264", "-c:a", "aac", "-threads", "1", source }, default);
        Assert.Equal(0, generated.ExitCode); const long limit = 90 * 1024;
        var result = await new TargetSizeConverter().ExecuteAsync(new() { SourceFilePath = source, Target = new("targetSize", "Size", "Size", isTool: true) { TargetSizeBytes = limit, VideoMaxHeight = 240 } }, default, null);
        Assert.True(result.Success, result.Message); Assert.InRange(new FileInfo(result.OutputPath).Length, 1, limit); var info = await MediaConverter.ProbeAsync(result.OutputPath, default); Assert.True(info.HasVideo); Assert.True(info.HasAudio); Assert.InRange(info.Duration, 2.9, 3.2);
    }
    [Fact]
    public void Perspective_Detects_Bright_Trapezoid_And_Rejects_Crossed_Corners()
    {
        using var image = new MagickImage(MagickColors.DimGray, 1000, 1000);
        image.Draw(new Drawables().FillColor(MagickColors.White).Polygon(new PointD(200, 80), new PointD(800, 120), new PointD(900, 900), new PointD(100, 850)));
        var corners = DocumentPerspective.Detect(image); Assert.NotNull(corners); Assert.InRange(corners[0], .17, .23); Assert.InRange(corners[1], .05, .11);
        DocumentPerspective.Apply(image, corners); Assert.InRange(image.Width, 750u, 850u); Assert.InRange(image.Height, 730u, 850u);
        Assert.Throws<ArgumentException>(() => DocumentPerspective.Validate(new[] { 0d, 0, 1, 1, 1, 0, 0, 1 }));
        using var blank = new MagickImage(MagickColors.White, 400, 400); Assert.Null(DocumentPerspective.Detect(blank));
    }
    [Fact]
    public async Task English_And_Arabic_Ocr_Create_A_Real_Searchable_Pdf_With_Two_Pages()
    {
        Assert.True(OcrService.Available, "OCR models must be copied with the test assets.");
        string english = Path.Combine(_root, "english.png"), arabic = Path.Combine(_root, "arabic.png");
        await RenderText(english, "Fliquora invoice number 12345", false); await RenderText(arabic, "فاتورة شركة الاختبار", true);
        var result = await new PdfConverter().ExecuteAsync(new() { SourceFilePath = english, SourceFilePaths = new[] { english, arabic }, Target = new("scanPDF", "Scan", "Scan", isTool: true) { ScanOcr = true, ScanMode = "gray", ScanDeskew = false, OcrLanguage = "ara+eng" } }, default, null);
        Assert.True(result.Success, result.Message);
        using var pdf = UglyToad.PdfPig.PdfDocument.Open(result.OutputPath); Assert.Equal(2, pdf.NumberOfPages);
        Assert.Contains("invoice", string.Join(" ", pdf.GetPage(1).GetWords().Select(w => w.Text)), StringComparison.OrdinalIgnoreCase);
        string arabicText = string.Concat(pdf.GetPage(2).Letters.Select(l => l.Value)); Assert.Contains(arabicText, c => c >= '\u0621' && c <= '\u064a'); Assert.True(pdf.GetPage(2).Letters.Count >= 10);
        Assert.True(arabicText.Contains("فاتورة") || arabicText.Contains("ةروتاف"), "Expected the Arabic word for invoice: " + arabicText);
    }
    private static Task RenderText(string path, string text, bool rtl)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                var visual = new DrawingVisual(); using (var dc = visual.RenderOpen()) { dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 1500, 360)); var formatted = new FormattedText(text, CultureInfo.GetCultureInfo(rtl ? "ar-EG" : "en-US"), rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, new Typeface("Arial"), 66, Brushes.Black, 1); dc.DrawText(formatted, new Point(rtl ? 1400 : 60, 130)); }
                var bitmap = new RenderTargetBitmap(1500, 360, 96, 96, PixelFormats.Pbgra32); bitmap.Render(visual); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using (var output = File.Create(path)) encoder.Save(output);
                string? qa = Environment.GetEnvironmentVariable("FLIQUORA_OCR_QA_DIR"); if (!string.IsNullOrWhiteSpace(qa)) { Directory.CreateDirectory(qa); File.Copy(path, Path.Combine(qa, Path.GetFileName(path)), true); } completion.SetResult();
            }
            catch (Exception ex) { completion.SetException(ex); }
        }); thread.SetApartmentState(ApartmentState.STA); thread.Start(); return completion.Task;
    }
    [Fact]
    public async Task Watched_Folder_Groups_Manual_Batch_And_Does_Not_Reprocess_After_Restart()
    {
        string input = Path.Combine(_root, "Inbox"), output = Path.Combine(_root, "Results"), state = Path.Combine(_root, "State"); Directory.CreateDirectory(input); Directory.CreateDirectory(output);
        var recipe = new RecipeDefinition { Name = "Package", Steps = new() { new() { Kind = RecipeStepKind.Zip } } };
        var rule = new WatchFolderRule { InputDirectory = input, OutputDirectory = output, RecipeId = recipe.Id, ManualBatch = true, Extensions = ".png" };
        var settings = new AutomationSettings { Recipes = new() { recipe }, WatchFolders = new() { rule } }; var queue = new JobQueueService();
        using (var service = new WatchFolderService(queue, state))
        {
            service.Configure(settings); await Wait(() => service.Status.Any(s => s.Message.StartsWith("Watching")));
            File.Copy(Image("one.png"), Path.Combine(input, "one.png")); File.Copy(Image("two.png"), Path.Combine(input, "two.png"));
            await Wait(() => service.Status.Any(s => s.Pending == 2)); Assert.Empty(queue.State.GetAllJobs()); service.RunPending(rule.Id);
            await Wait(() => queue.State.GetAllJobs().Any(j => j.Status == JobStatus.Completed)); await Wait(() => service.Status.Any(s => s.Message.StartsWith("Completed")));
            var job = Assert.Single(queue.State.GetAllJobs()); using var zip = ZipFile.OpenRead(Assert.Single(Directory.GetFiles(job.OutputPath))); Assert.Equal(2, zip.Entries.Count);
        }
        using (var restarted = new WatchFolderService(queue, state))
        {
            restarted.Configure(settings); await Wait(() => restarted.Status.Any(s => s.Message.StartsWith("Watching"))); Assert.Single(queue.State.GetAllJobs());
            // Files arriving while Fliquora is closed are processed on the next startup, not baselined away.
            restarted.Dispose(); File.Copy(Image("three.png"), Path.Combine(input, "three.png"));
        }
        using var third = new WatchFolderService(queue, state); third.Configure(settings); await Wait(() => third.Status.Any(s => s.Pending == 1));
    }
    [Fact]
    public void Watched_Folder_Rejects_Output_Loops_And_Network_Paths()
    {
        string input = Path.Combine(_root, "Inbox"); Directory.CreateDirectory(input);
        Assert.Throws<ArgumentException>(() => WatchFolderService.ValidateRule(new() { InputDirectory = input, OutputDirectory = Path.Combine(input, "Output") }));
        Assert.Throws<ArgumentException>(() => WatchFolderService.ValidateRule(new() { InputDirectory = @"\\server\share", OutputDirectory = _root }));
    }
    [Fact]
    public async Task Automatic_Folder_Waits_For_Writers_And_Pause_Resume_Discovers_New_Files()
    {
        string input = Path.Combine(_root, "AutomaticInbox"), output = Path.Combine(_root, "AutomaticResults"); Directory.CreateDirectory(input); Directory.CreateDirectory(output);
        string existing = Path.Combine(input, "existing.png"); File.Copy(Image("existing-source.png"), existing);
        var recipe = new RecipeDefinition { Steps = new() { new() { Kind = RecipeStepKind.ConvertImage, Format = "webp" } } };
        var rule = new WatchFolderRule { InputDirectory = input, OutputDirectory = output, RecipeId = recipe.Id, Extensions = ".png" }; var settings = new AutomationSettings { Recipes = new() { recipe }, WatchFolders = new() { rule } };
        var queue = new JobQueueService(); using var watch = new WatchFolderService(queue, Path.Combine(_root, "AutomaticState")); watch.Configure(settings);
        await Wait(() => watch.Status.Any(s => s.Message.StartsWith("Watching"))); Assert.Empty(queue.State.GetAllJobs());
        string next = Path.Combine(input, "new.png"); byte[] bytes = File.ReadAllBytes(Image("source.png"));
        using (var writer = new FileStream(next, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            await writer.WriteAsync(bytes); await writer.FlushAsync(); await Task.Delay(1200); Assert.Empty(queue.State.GetAllJobs());
            settings.Wheels[WheelType.Tools] = new() { Hidden = new() { "compress" } }; watch.Configure(settings);
        }
        await Wait(() => queue.State.GetAllJobs().Any(j => j.Status == JobStatus.Completed)); await Wait(() => watch.Status.Any(s => s.Message.StartsWith("Completed")));
        Assert.Single(queue.State.GetAllJobs()); rule.Enabled = false; watch.Configure(settings); File.Copy(Image("paused-source.png"), Path.Combine(input, "paused.png")); await Task.Delay(900); Assert.Single(queue.State.GetAllJobs());
        rule.Enabled = true; watch.Configure(settings); await Wait(() => queue.State.GetAllJobs().Count(j => j.Status == JobStatus.Completed) == 2); Assert.DoesNotContain(queue.State.GetAllJobs(), j => j.SourceFilePath == existing);
    }
    [Fact]
    public void Cross_Workflow_Output_Loops_Are_Rejected_And_Missing_Input_Is_Retained_In_Settings()
    {
        string a = Path.Combine(_root, "A"), b = Path.Combine(_root, "B"), c = Path.Combine(_root, "C"); Directory.CreateDirectory(a); Directory.CreateDirectory(b);
        var recipe = new RecipeDefinition { Steps = new() { new() { Kind = RecipeStepKind.Zip } } };
        var settings = new AutomationSettings { Recipes = new() { recipe }, WatchFolders = new() { new() { InputDirectory = a, OutputDirectory = Path.Combine(b, "output"), RecipeId = recipe.Id }, new() { InputDirectory = b, OutputDirectory = c, RecipeId = recipe.Id } } };
        Assert.Throws<ArgumentException>(() => AutomationStore.Validate(settings));
        settings.WatchFolders.RemoveAt(1); settings.WatchFolders[0].OutputDirectory = c; Directory.Delete(a); var store = new AutomationStore(Path.Combine(_root, "missing-state")); store.Save(settings);
        var reloaded = new AutomationStore(Path.Combine(_root, "missing-state")); Assert.Null(reloaded.LoadError); Assert.Single(reloaded.Settings.WatchFolders);
        using var watch = new WatchFolderService(new JobQueueService(), Path.Combine(_root, "journal")); watch.Configure(reloaded.Settings); Assert.Contains(watch.Status, s => s.Message.Contains("does not exist"));
    }
    private static async Task Wait(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(18)); while (!condition()) await Task.Delay(50, timeout.Token);
    }
}
