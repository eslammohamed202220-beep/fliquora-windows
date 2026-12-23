using System.Collections.Concurrent;
using System.IO;
using Fliquora.Core.Converters;
using Fliquora.Core.Models;

namespace Fliquora.Core.Services;

public sealed class JobQueueService
{
    private readonly IReadOnlyList<IFileConverter> _converters;
    private readonly SemaphoreSlim _throttle;
    private readonly Func<AppSettings>? _preferences;
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _cancellations = new();
    private readonly ConcurrentDictionary<string, byte> _retrying = new();
    public ObservableQueue State { get; } = new();
    public event Action<ConversionJob>? JobStarted, JobUpdated, JobFinished;
    public event Action<int, int>? OverallProgressChanged;
    public event Action? AllCompleted;
    public event Action<IReadOnlyList<ConversionJob>>? BatchCompleted, BatchStarted;

    public JobQueueService(int maxConcurrency = 4, Func<AppSettings>? preferences = null,
        IEnumerable<IFileConverter>? converters = null)
    {
        _preferences = preferences;
        int limit = Math.Clamp(preferences?.Invoke().MaxConcurrentJobs ?? maxConcurrency, 1, 8);
        _throttle = new SemaphoreSlim(limit, limit);
        _converters = converters?.ToArray() ?? new IFileConverter[]
            { new RecipeConverter(), new TargetSizeConverter(), new WordPdfConverter(), new PdfDocumentConverter(), new PdfConverter(), new ImageConverter(), new MediaConverter(), new SpreadsheetConverter(), new OfficeNativeConverter(), new OfficeConverter(), new ArchiveConverter() };
    }

    public Task<IReadOnlyList<ConversionJob>> EnqueueBatchAsync(IEnumerable<string> filePaths, WheelTarget target)
        => EnqueueAsync(filePaths, target, OutputDirectoryFromPreferences(), null);

    public Task<IReadOnlyList<ConversionJob>> EnqueueToFolderAsync(IEnumerable<string> files, WheelTarget target, string outputDirectory, CancellationToken ct = default)
        => EnqueueAsync(files, target, outputDirectory, null, ct);

    private string? OutputDirectoryFromPreferences()
    {
        var settings = _preferences?.Invoke();
        return settings?.OutputMode == OutputFolderMode.CustomDirectory ? settings.CustomOutputDirectory : null;
    }

    /// <summary>A retry is a new operation with the original parameters and output folder.</summary>
    public async Task<IReadOnlyList<ConversionJob>> RetryAsync(ConversionJob previous)
    {
        if (previous.Status is not (JobStatus.Failed or JobStatus.Cancelled))
            throw new InvalidOperationException("Only failed or cancelled operations can be retried.");
        if (!_retrying.TryAdd(previous.JobId, 0))
            throw new InvalidOperationException("This operation is already being retried.");
        try
        {
            var files = previous.SourceFilePaths.Count > 0 ? previous.SourceFilePaths : new[] { previous.SourceFilePath };
            return await EnqueueAsync(files, previous.Target, previous.OutputDirectory, previous.JobId);
        }
        finally { _retrying.TryRemove(previous.JobId, out _); }
    }

    private async Task<IReadOnlyList<ConversionJob>> EnqueueAsync(IEnumerable<string> filePaths, WheelTarget target,
        string? outputDirectory, string? retryOf, CancellationToken cancellationToken = default)
    {
        var files = filePaths.ToArray();
        if (files.Length == 0) return Array.Empty<ConversionJob>();
        if (outputDirectory != null && !Path.IsPathFullyQualified(outputDirectory))
            throw new ArgumentException("Choose an absolute output folder.");
        var operation = target.Copy();
        bool combined = PdfConverter.IsCombined(files, operation) || operation.Id == "zip" || operation.Recipe != null;
        var jobs = (combined ? files.Take(1) : files).Select(path => new ConversionJob
        {
            SourceFilePath = path, OutputDirectory = outputDirectory,
            SourceFilePaths = combined ? files.ToArray() : new[] { path },
            Target = operation.Copy(), RetryOfJobId = retryOf
        }).ToArray();
        foreach (var job in jobs)
        {
            State.AddJob(job);
            _cancellations[job.JobId] = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        }
        int completed = 0;
        BatchStarted?.Invoke(jobs);
        await Task.WhenAll(jobs.Select(async job =>
        {
            var cancellation = _cancellations[job.JobId];
            var ct = cancellation.Token;
            bool acquired = false;
            try
            {
                await _throttle.WaitAsync(ct).ConfigureAwait(false);
                acquired = true;
                ct.ThrowIfCancellationRequested();
                job.Status = JobStatus.Processing;
                JobStarted?.Invoke(job);
                if (!File.Exists(job.SourceFilePath) && !Directory.Exists(job.SourceFilePath))
                    throw new FileNotFoundException("The source is no longer available. Restore it and retry.");
                if (outputDirectory != null) Directory.CreateDirectory(outputDirectory);
                var converter = _converters.FirstOrDefault(c => c.CanHandle(job.SourceFilePath, job.Target))
                    ?? throw new NotSupportedException("This file and operation are not supported together.");
                var progress = new Progress<double>(value =>
                {
                    if (job.Status != JobStatus.Processing) return;
                    job.Progress = double.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0;
                    JobUpdated?.Invoke(job);
                });
                var result = await converter.ExecuteAsync(job, ct, progress).ConfigureAwait(false);
                // A published output is a success even if cancellation races with the final move.
                if (result.Success)
                {
                    job.OutputPath = result.OutputPath; job.WarningMessage = result.Message; job.Progress = 1; job.Status = JobStatus.Completed;
                }
                else
                {
                    ct.ThrowIfCancellationRequested();
                    job.ErrorMessage = result.Message; job.Status = JobStatus.Failed;
                }
            }
            catch (OperationCanceledException) { job.Status = JobStatus.Cancelled; }
            catch (Exception ex) { job.ErrorMessage = ex.Message; job.Status = JobStatus.Failed; }
            finally
            {
                job.CompletedAt = DateTime.UtcNow;
                _cancellations.TryRemove(job.JobId, out _);
                cancellation.Dispose();
                if (acquired) _throttle.Release();
                JobFinished?.Invoke(job);
                OverallProgressChanged?.Invoke(Interlocked.Increment(ref completed), jobs.Length);
            }
        }));
        if (_cancellations.IsEmpty) AllCompleted?.Invoke();
        BatchCompleted?.Invoke(jobs);
        return jobs;
    }

    public bool Cancel(string jobId)
    {
        if (!_cancellations.TryGetValue(jobId, out var cancellation)) return false;
        try { cancellation.Cancel(); return true; } catch (ObjectDisposedException) { return false; }
    }
    public void CancelAll() { foreach (string id in _cancellations.Keys) Cancel(id); }
}

public sealed class ObservableQueue
{
    private readonly List<ConversionJob> _jobs = new();
    private readonly object _lock = new();
    public void AddJob(ConversionJob job)
    {
        lock (_lock)
        {
            _jobs.Add(job);
            while (_jobs.Count > 200)
            {
                int i = _jobs.FindIndex(j => j.Status is not (JobStatus.Pending or JobStatus.Processing));
                if (i < 0) break;
                _jobs.RemoveAt(i);
            }
        }
    }
    public List<ConversionJob> GetAllJobs() { lock (_lock) return new(_jobs); }
    public void Clear() { lock (_lock) _jobs.RemoveAll(j => j.Status is not (JobStatus.Pending or JobStatus.Processing)); }
}

