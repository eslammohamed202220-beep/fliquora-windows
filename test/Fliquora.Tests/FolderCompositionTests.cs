using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Fliquora.Core.Converters;
using Fliquora.Core.Models;
using Fliquora.Core.Services;
using ImageMagick;

namespace Fliquora.Tests;

public sealed class FolderCompositionTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "FliquoraFolderComposition_" + Guid.NewGuid().ToString("N"));
    public FolderCompositionTests() => Directory.CreateDirectory(_root);
    public void Dispose()
    {
        for (int attempt = 0; ; attempt++)
            try { Directory.Delete(_root, true); return; }
            catch (IOException) when (attempt < 20) { Thread.Sleep(100); }
    }
    private WatchFolderRule Rule(params RecipeDefinition[] actions)
    {
        string input = Path.Combine(_root, "Input"), output = Path.Combine(_root, "Output");
        Directory.CreateDirectory(input); Directory.CreateDirectory(output);
        var rule = new WatchFolderRule { Name = "My folder", InputDirectory = input, OutputDirectory = output, Extensions = ".png", ManualBatch = true };
        rule.SetRecipeIds(actions.Select(a => a.Id)); return rule;
    }
    private static RecipeDefinition Action(string name, params RecipeStep[] steps) => new() { Name = name, Steps = steps.ToList() };
    private string Image(string path)
    {
        using var image = new MagickImage(MagickColors.CornflowerBlue, 480, 320); image.Write(path); return path;
    }

    [Fact]
    public void Legacy_Identifier_Falls_Back_And_Setter_Synchronizes_Ordered_Ids()
    {
        string a = Guid.NewGuid().ToString("N"), b = Guid.NewGuid().ToString("N");
        var rule = new WatchFolderRule { RecipeId = a };
        Assert.Equal(new[] { a }, rule.GetRecipeIds());
        rule.SetRecipeIds(new[] { b, a });
        Assert.Equal(b, rule.RecipeId); Assert.Equal(new[] { b, a }, rule.GetRecipeIds());
        rule.RecipeId = "stale-legacy-value";
        Assert.Equal(new[] { b, a }, rule.GetRecipeIds());
        var copy = rule.Copy(); copy.RecipeIds.Reverse();
        Assert.Equal(new[] { b, a }, rule.GetRecipeIds());
        rule.SetRecipeIds(Array.Empty<string>()); Assert.Empty(rule.GetRecipeIds()); Assert.Equal("", rule.RecipeId);
    }

    [Fact]
    public void Store_Loads_Legacy_Single_Action_And_Migrates_On_Save_Without_Losing_Rules()
    {
        var action = Action("Convert", new RecipeStep { Kind = RecipeStepKind.ConvertImage });
        var rule = Rule(action); rule.RecipeIds.Clear();
        var settings = new AutomationSettings { Recipes = new() { action }, WatchFolders = new() { rule } };
        string state = Path.Combine(_root, "State"); Directory.CreateDirectory(state);
        string file = Path.Combine(state, "automation.json");
        // Simulate 1.8's JSON with no list property at all.
        string oldJson = JsonSerializer.Serialize(settings).Replace("\"RecipeIds\":[],", ""); File.WriteAllText(file, oldJson);
        var store = new AutomationStore(state); Assert.Null(store.LoadError);
        var loaded = Assert.Single(store.Settings.WatchFolders); Assert.Equal(new[] { action.Id }, loaded.RecipeIds);
        Assert.Equal(oldJson, File.ReadAllText(file)); // Loading does not overwrite the user's original settings.
        store.Save(store.Settings);
        var reloaded = new AutomationStore(state); Assert.Null(reloaded.LoadError);
        Assert.Equal(new[] { action.Id }, Assert.Single(reloaded.Settings.WatchFolders).RecipeIds);
        Assert.Equal(1, reloaded.Settings.SchemaVersion); Assert.Single(reloaded.Settings.Recipes);
    }

    [Fact]
    public void Composition_Preserves_Order_Copies_Steps_And_Publishes_As_One_Recipe()
    {
        var resize = Action("Resize", new RecipeStep { Kind = RecipeStepKind.ResizeImage, Width = 180, Height = 180 });
        var convert = Action("WebP", new RecipeStep { Kind = RecipeStepKind.ConvertImage, Format = "webp" });
        var package = Action("Delivery", new RecipeStep { Kind = RecipeStepKind.Rename, NamePattern = "Delivery-{index}" }, new RecipeStep { Kind = RecipeStepKind.Zip });
        var rule = Rule(resize, convert, package); rule.Name = "Client: deliveries";
        var composed = FolderActions.Resolve(rule, new[] { package, resize, convert });
        Assert.Equal(rule.Id, composed.Id); Assert.False(composed.ShowOnWheel); Assert.Equal("Client  deliveries", composed.Name);
        Assert.Equal(new[] { RecipeStepKind.ResizeImage, RecipeStepKind.ConvertImage, RecipeStepKind.Rename, RecipeStepKind.Zip }, composed.Steps.Select(s => s.Kind));
        resize.Steps[0].Width = 999; convert.Steps.Clear();
        Assert.Equal(180, composed.Steps[0].Width); Assert.Equal("webp", composed.Steps[1].Format);
    }

    [Fact]
    public void Composition_Rejects_Missing_Actions_Too_Many_Steps_And_Incompatible_Order()
    {
        var resize = Action("Resize", new RecipeStep { Kind = RecipeStepKind.ResizeImage });
        var zip = Action("ZIP", new RecipeStep { Kind = RecipeStepKind.Zip });
        var pdf = Action("PDF", new RecipeStep { Kind = RecipeStepKind.ImagesToPdf });
        var rule = Rule(resize); rule.SetRecipeIds(new[] { Guid.NewGuid().ToString("N") });
        Assert.Contains("missing", Assert.Throws<ArgumentException>(() => FolderActions.Resolve(rule, new[] { resize })).Message);
        rule.SetRecipeIds(new[] { zip.Id, resize.Id });
        Assert.Contains("ZIP", Assert.Throws<ArgumentException>(() => FolderActions.Resolve(rule, new[] { resize, zip })).Message);
        rule.SetRecipeIds(new[] { pdf.Id, resize.Id });
        Assert.Throws<ArgumentException>(() => FolderActions.Resolve(rule, new[] { resize, pdf }));
        var six = Action("Six steps", Enumerable.Range(0, 6).Select(_ => new RecipeStep { Kind = RecipeStepKind.ResizeImage }).ToArray());
        rule.SetRecipeIds(new[] { six.Id, six.Id }); Assert.Equal(12, FolderActions.Resolve(rule, new[] { six }).Steps.Count);
        rule.SetRecipeIds(new[] { six.Id, six.Id, resize.Id });
        Assert.Contains("12", Assert.Throws<ArgumentException>(() => FolderActions.Resolve(rule, new[] { resize, six })).Message);
        rule.SetRecipeIds(Array.Empty<string>()); Assert.Throws<ArgumentException>(() => FolderActions.Resolve(rule, new[] { resize }));
    }

    [Fact]
    public void Invalid_Composed_Save_Preserves_Previous_File_And_Loop_Protection()
    {
        var resize = Action("Resize", new RecipeStep { Kind = RecipeStepKind.ResizeImage });
        var zip = Action("ZIP", new RecipeStep { Kind = RecipeStepKind.Zip });
        var rule = Rule(resize); var settings = new AutomationSettings { Recipes = new() { resize, zip }, WatchFolders = new() { rule } };
        var store = new AutomationStore(Path.Combine(_root, "State")); store.Save(settings); string before = File.ReadAllText(store.FilePath);
        rule.SetRecipeIds(new[] { zip.Id, resize.Id }); Assert.Throws<ArgumentException>(() => store.Save(settings)); Assert.Equal(before, File.ReadAllText(store.FilePath));
        rule.SetRecipeIds(new[] { resize.Id, zip.Id }); rule.OutputDirectory = Path.Combine(rule.InputDirectory, "Bad output");
        Assert.Throws<ArgumentException>(() => AutomationStore.Validate(settings));
    }

    [Fact]
    public async Task Real_Folder_Runs_Three_Actions_Sequentially_Into_One_Final_Zip_And_Preserves_Originals()
    {
        var resize = Action("Resize", new RecipeStep { Kind = RecipeStepKind.ResizeImage, Width = 180, Height = 180 });
        var convert = Action("WebP", new RecipeStep { Kind = RecipeStepKind.ConvertImage, Format = "webp" });
        var package = Action("Package", new RecipeStep { Kind = RecipeStepKind.Rename, NamePattern = "Photo-{index}" }, new RecipeStep { Kind = RecipeStepKind.Zip });
        var rule = Rule(resize, convert, package); rule.ProcessExisting = true;
        var sources = new[] { Image(Path.Combine(rule.InputDirectory, "one.png")), Image(Path.Combine(rule.InputDirectory, "two.png")) };
        var hashes = sources.Select(f => SHA256.HashData(File.ReadAllBytes(f))).ToArray();
        var settings = new AutomationSettings { Recipes = new() { resize, convert, package }, WatchFolders = new() { rule } };
        var queue = new JobQueueService(); using var watch = new WatchFolderService(queue, Path.Combine(_root, "Journal"));
        watch.Configure(settings); await Wait(() => watch.Status.Any(s => s.Pending == 2)); watch.RunPending(rule.Id);
        await Wait(() => watch.Status.Any(s => s.Message.StartsWith("Completed")));
        var job = Assert.Single(queue.State.GetAllJobs()); Assert.Equal(JobStatus.Completed, job.Status); Assert.Equal(4, job.Target.Recipe!.Steps.Count);
        string resultFolder = Assert.Single(Directory.GetDirectories(rule.OutputDirectory)); Assert.Equal(job.OutputPath, resultFolder);
        using var archive = ZipFile.OpenRead(Assert.Single(Directory.GetFiles(resultFolder)));
        Assert.Equal(new[] { "Photo-001.webp", "Photo-002.webp" }, archive.Entries.Select(e => e.Name));
        foreach (var entry in archive.Entries)
        {
            using var stream = entry.Open(); using var image = new MagickImage(stream);
            Assert.Equal(MagickFormat.WebP, image.Format); Assert.Equal(180u, image.Width); Assert.Equal(120u, image.Height);
        }
        for (int i = 0; i < sources.Length; i++) Assert.Equal(hashes[i], SHA256.HashData(File.ReadAllBytes(sources[i])));
        Assert.Equal(2, Directory.GetFiles(rule.InputDirectory).Length);
    }

    [Fact]
    public async Task Active_Session_Snapshots_All_Actions_And_Updates_When_Later_Action_Changes()
    {
        var resize = Action("Resize", new RecipeStep { Kind = RecipeStepKind.ResizeImage, Width = 180, Height = 180 });
        var convert = Action("Format", new RecipeStep { Kind = RecipeStepKind.ConvertImage, Format = "webp" });
        var rule = Rule(resize, convert); rule.ManualBatch = false; rule.ProcessExisting = true;
        Image(Path.Combine(rule.InputDirectory, "first.png"));
        var settings = new AutomationSettings { Recipes = new() { resize, convert }, WatchFolders = new() { rule } };
        var gate = new FirstRunGate(); var queue = new JobQueueService(converters: new[] { gate });
        using var watch = new WatchFolderService(queue, Path.Combine(_root, "Journal")); watch.Configure(settings);
        await gate.Started.Task.WaitAsync(TimeSpan.FromSeconds(15));
        convert.Steps[0].Format = "jpg"; // Editing draft settings alone cannot mutate the active run.
        gate.Release.TrySetResult();
        await Wait(() => watch.Status.Any(s => s.Message.StartsWith("Completed")));
        var first = Assert.Single(queue.State.GetAllJobs()); Assert.Equal(JobStatus.Completed, first.Status);
        Assert.EndsWith(".webp", Assert.Single(Directory.GetFiles(first.OutputPath)));
        watch.Configure(settings);
        Image(Path.Combine(rule.InputDirectory, "second.png"));
        await Wait(() => queue.State.GetAllJobs().Count(j => j.Status == JobStatus.Completed) == 2);
        var second = queue.State.GetAllJobs().Last(); Assert.EndsWith(".jpg", Assert.Single(Directory.GetFiles(second.OutputPath)));
    }

    [Fact]
    public async Task Folder_Combines_Photos_Then_Recognizes_Text_Using_Two_Saved_Actions()
    {
        var pdf = Action("Combine pages", new RecipeStep { Kind = RecipeStepKind.ImagesToPdf });
        var ocr = Action("Recognize text", new RecipeStep { Kind = RecipeStepKind.ScanPdf, Ocr = true, OcrLanguage = "eng" });
        var rule = Rule(pdf, ocr); rule.ProcessExisting = true;
        var sources = Enumerable.Range(1, 2).Select(index =>
        {
            string path = Path.Combine(rule.InputDirectory, $"page-{index}.png");
            using var image = new MagickImage(MagickColors.White, 1100, 500);
            image.Draw(new ImageMagick.Drawing.Drawables().Font("Arial").FontPointSize(58).FillColor(MagickColors.Black).Text(60, 180, $"Invoice number {index}2345"));
            image.Write(path); return path;
        }).ToArray();
        var hashes = sources.Select(file => SHA256.HashData(File.ReadAllBytes(file))).ToArray();
        var queue = new JobQueueService(); using var watch = new WatchFolderService(queue, Path.Combine(_root, "Journal"));
        watch.Configure(new() { Recipes = new() { pdf, ocr }, WatchFolders = new() { rule } });
        await Wait(() => watch.Status.Any(s => s.Pending == 2)); watch.RunPending(rule.Id);
        await Wait(() => queue.State.GetAllJobs().Any(job => job.Status is JobStatus.Completed or JobStatus.Failed));
        var job = Assert.Single(queue.State.GetAllJobs()); Assert.True(job.Status == JobStatus.Completed, job.ErrorMessage);
        string folder = Assert.Single(Directory.GetDirectories(rule.OutputDirectory));
        string documentPath = Assert.Single(Directory.GetFiles(folder)); Assert.EndsWith(".pdf", documentPath);
        using var document = UglyToad.PdfPig.PdfDocument.Open(documentPath); Assert.Equal(2, document.NumberOfPages);
        foreach (var page in document.GetPages()) Assert.Contains("Invoice", string.Join(" ", page.GetWords().Select(word => word.Text)), StringComparison.OrdinalIgnoreCase);
        for (int i = 0; i < sources.Length; i++) Assert.Equal(hashes[i], SHA256.HashData(File.ReadAllBytes(sources[i])));
    }

    [Fact]
    public async Task Editing_Second_Action_Cancels_Active_Snapshot_And_Retries_Without_Publishing_Stale_Output()
    {
        var resize = Action("Resize", new RecipeStep { Kind = RecipeStepKind.ResizeImage, Width = 180, Height = 180 });
        var convert = Action("Format", new RecipeStep { Kind = RecipeStepKind.ConvertImage, Format = "webp" });
        var rule = Rule(resize, convert); rule.ManualBatch = false; rule.ProcessExisting = true;
        string source = Image(Path.Combine(rule.InputDirectory, "first.png")); byte[] before = SHA256.HashData(File.ReadAllBytes(source));
        var settings = new AutomationSettings { Recipes = new() { resize, convert }, WatchFolders = new() { rule } };
        var gate = new FirstRunGate(); var queue = new JobQueueService(converters: new[] { gate });
        using var watch = new WatchFolderService(queue, Path.Combine(_root, "Journal")); watch.Configure(settings);
        await gate.Started.Task.WaitAsync(TimeSpan.FromSeconds(15));
        convert.Steps[0].Format = "jpg"; watch.Configure(settings);
        await Wait(() => queue.State.GetAllJobs().Any(j => j.Status == JobStatus.Cancelled));
        await Wait(() => queue.State.GetAllJobs().Any(j => j.Status == JobStatus.Completed));
        Assert.Equal(2, queue.State.GetAllJobs().Count);
        string finalFolder = Assert.Single(Directory.GetDirectories(rule.OutputDirectory));
        Assert.EndsWith(".jpg", Assert.Single(Directory.GetFiles(finalFolder)));
        Assert.Equal(before, SHA256.HashData(File.ReadAllBytes(source)));
    }

    [Theory]
    [InlineData("ara", "Arabic")]
    [InlineData("arb", "Arabic")]
    [InlineData("eng", "English")]
    [InlineData("ara+eng", "Arabic + English")]
    public void User_Facing_Ocr_Text_Uses_Full_Language_Names(string code, string expected)
    {
        Assert.Equal(expected, OcrLanguages.DisplayName(code));
        Assert.EndsWith(expected, new RecipeStep { Kind = RecipeStepKind.ScanPdf, Ocr = true, OcrLanguage = code }.ToString());
    }

    private static async Task Wait(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        while (!condition()) await Task.Delay(50, timeout.Token);
    }
    private sealed class FirstRunGate : IFileConverter
    {
        private int _runs;
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool CanHandle(string sourcePath, WheelTarget target) => target.Recipe != null;
        public async Task<ConversionResult> ExecuteAsync(ConversionJob job, CancellationToken cancellationToken, IProgress<double>? progress)
        {
            if (Interlocked.Increment(ref _runs) == 1) { Started.TrySetResult(); await Release.Task.WaitAsync(cancellationToken); }
            return await new RecipeConverter().ExecuteAsync(job, cancellationToken, progress);
        }
    }
}
