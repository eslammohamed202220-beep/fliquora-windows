using ImageMagick;
using System.IO;
using Fliquora.Core.Converters;
using Fliquora.Core.Models;
using Fliquora.Core.Services;

namespace Fliquora.Tests;

public sealed class ActivityTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "FliquoraActivity_" + Guid.NewGuid().ToString("N"));
    public ActivityTests() => Directory.CreateDirectory(_root);
    public void Dispose() => Directory.Delete(_root, true);
    private string Source(string name = "source.png")
    {
        string path = Path.Combine(_root, name);
        using var image = new MagickImage(MagickColors.Orange, 120, 60); image.Write(path); return path;
    }
    private static WheelTarget Jpeg() => new("jpg", "JPG", "Convert to JPEG");

    [Fact]
    public async Task Cancelling_One_Queued_Job_Does_Not_Cancel_Its_Siblings()
    {
        var queue = new JobQueueService(1);
        queue.BatchStarted += jobs => Assert.True(queue.Cancel(jobs[1].JobId));
        var jobs = await queue.EnqueueBatchAsync(new[] { Source(), Source("two.png"), Source("three.png") }, Jpeg());
        Assert.Equal(new[] { JobStatus.Completed, JobStatus.Cancelled, JobStatus.Completed }, jobs.Select(j => j.Status));
        Assert.False(queue.Cancel(jobs[0].JobId));
        Assert.False(File.Exists(Path.Combine(_root, "two.jpg")));
    }

    [Fact]
    public async Task Cancelling_A_Running_Job_Releases_The_Slot_For_The_Next_Job()
    {
        var converter = new BlockingConverter(); var queue = new JobQueueService(1, converters: new[] { converter });
        var firstStarted = new TaskCompletionSource<ConversionJob>(TaskCreationOptions.RunContinuationsAsynchronously);
        queue.JobStarted += job => firstStarted.TrySetResult(job);
        var batch = queue.EnqueueBatchAsync(new[] { Source(), Source("two.png") }, Jpeg());
        var first = await firstStarted.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.True(queue.Cancel(first.JobId));
        await converter.SecondStarted.Task.WaitAsync(TimeSpan.FromSeconds(3));
        converter.Release.TrySetResult();
        var jobs = await batch.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(JobStatus.Cancelled, jobs[0].Status); Assert.Equal(JobStatus.Completed, jobs[1].Status);
    }

    [Fact]
    public async Task Retry_Uses_Original_Parameters_And_Folder_After_Preferences_Change()
    {
        string source = Path.Combine(_root, "damaged.png"); File.WriteAllText(source, "broken");
        var settings = new AppSettings { OutputMode = OutputFolderMode.CustomDirectory, CustomOutputDirectory = Path.Combine(_root, "original destination") };
        var queue = new JobQueueService(preferences: () => settings);
        var failed = Assert.Single(await queue.EnqueueBatchAsync(new[] { source }, Jpeg()));
        Assert.Equal(JobStatus.Failed, failed.Status);
        Source("damaged.png"); settings.CustomOutputDirectory = Path.Combine(_root, "new destination");
        var retry = Assert.Single(await queue.RetryAsync(failed));
        Assert.Equal(JobStatus.Completed, retry.Status); Assert.Equal(failed.JobId, retry.RetryOfJobId);
        Assert.NotEqual(failed.JobId, retry.JobId); Assert.Equal(failed.OutputDirectory, Path.GetDirectoryName(retry.OutputPath));
        using var output = new MagickImage(retry.OutputPath); Assert.Equal(MagickFormat.Jpeg, output.Format);
        Assert.Equal(JobStatus.Failed, failed.Status); Assert.True(File.Exists(source));
    }

    [Fact]
    public async Task Combined_Pdf_Retry_Retains_All_Inputs_And_Order()
    {
        string first = Source(); string missing = Path.Combine(_root, "missing.png");
        var queue = new JobQueueService();
        var failed = Assert.Single(await queue.EnqueueBatchAsync(new[] { first, missing }, new WheelTarget("pdf", "PDF", "Create PDF")));
        Assert.Equal(JobStatus.Failed, failed.Status); Source("missing.png");
        var retry = Assert.Single(await queue.RetryAsync(failed));
        Assert.Equal(JobStatus.Completed, retry.Status); Assert.Equal(new[] { first, missing }, retry.SourceFilePaths);
        using var pdf = PdfSharp.Pdf.IO.PdfReader.Open(retry.OutputPath); Assert.Equal(2, pdf.PageCount);
    }

    [Fact]
    public async Task Retry_Rejects_Completed_Work_And_Concurrent_Duplicate_Retries()
    {
        var converter = new BlockingConverter(); var queue = new JobQueueService(1, converters: new[] { converter });
        var previous = new ConversionJob { SourceFilePath = Source(), Target = Jpeg(), Status = JobStatus.Failed };
        var retry = queue.RetryAsync(previous);
        await Assert.ThrowsAsync<InvalidOperationException>(() => queue.RetryAsync(previous));
        converter.Release.TrySetResult(); var completed = Assert.Single(await retry);
        await Assert.ThrowsAsync<InvalidOperationException>(() => queue.RetryAsync(completed));
    }

    [Fact]
    public async Task Queue_Snapshots_Target_Settings_Before_Asynchronous_Work()
    {
        var target = Jpeg(); var queue = new JobQueueService();
        queue.BatchStarted += _ => { target.Id = "invalid"; target.Extension = "invalid"; };
        var job = Assert.Single(await queue.EnqueueBatchAsync(new[] { Source() }, target));
        Assert.Equal(JobStatus.Completed, job.Status); Assert.Equal("jpg", job.Target.Id);
    }

    [Fact]
    public void History_Does_Not_Write_File_Paths_To_Disk_By_Default()
    {
        var store = new ActivityStore(_root); store.Record(new ConversionJob { SourceFilePath = "private.png" });
        Assert.Single(store.Snapshot()); Assert.False(File.Exists(Path.Combine(_root, "activity.json")));
    }

    [Fact]
    public void Remembered_Interrupted_Operations_Are_Cancelled_And_Retriable()
    {
        var store = new ActivityStore(_root, persist: true);
        store.Record(new ConversionJob { SourceFilePath = Source(), Target = Jpeg(), Status = JobStatus.Processing });
        var record = Assert.Single(new ActivityStore(_root, persist: true).Snapshot());
        Assert.Equal(JobStatus.Cancelled, record.Status); Assert.Contains("Interrupted", record.ErrorMessage);
        Assert.Empty(Directory.GetFiles(_root, "*.tmp"));
    }

    [Fact]
    public void Turning_Off_Remembered_Activity_Removes_Saved_Metadata_And_Keeps_Session()
    {
        var store = new ActivityStore(_root, persist: true); store.Record(new ConversionJob());
        Assert.True(File.Exists(Path.Combine(_root, "activity.json"))); store.SetPersistence(false);
        Assert.False(File.Exists(Path.Combine(_root, "activity.json"))); Assert.Single(store.Snapshot());
    }

    [Fact]
    public void Activity_Snapshots_Are_Isolated_And_Clearing_Keeps_Active_Work()
    {
        var store = new ActivityStore(_root);
        var job = new ConversionJob { SourceFilePaths = new[] { "a.png", "b.png" }, Target = Jpeg(), Status = JobStatus.Completed };
        store.Record(job); job.Target.Id = "changed";
        Assert.Equal("jpg", Assert.Single(store.Snapshot()).Target.Id);
        var copy = Assert.Single(store.Snapshot()); copy.Target.Id = "changed again";
        Assert.Equal("jpg", Assert.Single(store.Snapshot()).Target.Id);
        store.Record(new ConversionJob { Status = JobStatus.Processing }); store.ClearCompleted();
        Assert.Equal(JobStatus.Processing, Assert.Single(store.Snapshot()).Status);
    }

    [Fact]
    public void Activity_Is_Bounded_And_Corruption_Does_Not_Prevent_New_Operations()
    {
        File.WriteAllText(Path.Combine(_root, "activity.json"), "broken json");
        var store = new ActivityStore(_root, persist: true); Assert.NotNull(store.LastError);
        for (int i = 0; i < 110; i++) store.Record(new ConversionJob { SourceFilePath = i.ToString(), Status = JobStatus.Completed });
        Assert.Equal(100, store.Snapshot().Count); Assert.Null(store.LastError);
        Assert.Equal(100, new ActivityStore(_root, persist: true).Snapshot().Count);
    }

    [Fact]
    public async Task Successful_Publication_Wins_Over_Last_Moment_Cancellation()
    {
        var converter = new BlockingConverter(); var queue = new JobQueueService(1, converters: new[] { converter });
        queue.JobStarted += job => { queue.Cancel(job.JobId); converter.IgnoreCancellation = true; converter.Release.TrySetResult(); };
        var job = Assert.Single(await queue.EnqueueBatchAsync(new[] { Source() }, Jpeg()));
        Assert.Equal(JobStatus.Completed, job.Status);
    }

    private sealed class BlockingConverter : IFileConverter
    {
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource SecondStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool IgnoreCancellation { get; set; }
        private int _started;
        public bool CanHandle(string path, WheelTarget target) => true;
        public async Task<ConversionResult> ExecuteAsync(ConversionJob job, CancellationToken ct, IProgress<double>? progress)
        {
            if (Interlocked.Increment(ref _started) == 2) SecondStarted.TrySetResult();
            await Release.Task.WaitAsync(IgnoreCancellation ? CancellationToken.None : ct);
            return new ConversionResult { Success = true, OutputPath = job.SourceFilePath };
        }
    }
}
