using System.IO;
using System.Text.Json;
using Fliquora.Core.Models;

namespace Fliquora.Core.Services;

/// <summary>Local operation metadata only. Disk persistence is explicitly opt-in.</summary>
public sealed class ActivityStore
{
    private readonly object _sync = new();
    private readonly List<ConversionJob> _records = new();
    private readonly string _file;
    private bool _persist;
    public string? LastError { get; private set; }
    public event Action? Changed;
    public ActivityStore(string? directory = null, bool persist = false)
    {
        _file = Path.Combine(directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Fliquora"), "activity.json");
        _persist = persist;
        if (!persist) { DeleteSaved(); return; }
        try
        {
            if (!File.Exists(_file)) return;
            if (new FileInfo(_file).Length > 4 * 1024 * 1024) throw new IOException("The saved activity file is too large.");
            var saved = JsonSerializer.Deserialize<List<ConversionJob>>(File.ReadAllText(_file)) ?? new();
            foreach (var job in saved.TakeLast(100))
            {
                if (string.IsNullOrWhiteSpace(job.JobId) || job.Target == null || job.SourceFilePaths == null) continue;
                if (job.Status is JobStatus.Pending or JobStatus.Processing)
                { job.Status = JobStatus.Cancelled; job.ErrorMessage = "Interrupted when Fliquora closed. You can retry this operation."; job.CompletedAt = DateTime.UtcNow; }
                _records.Add(job);
            }
        }
        catch { LastError = "Saved activity could not be read. New operations will still appear here."; }
    }
    public IReadOnlyList<ConversionJob> Snapshot()
    { lock (_sync) return _records.Select(Clone).OrderByDescending(j => j.CreatedAt).ToArray(); }

    public void Record(ConversionJob job) => RecordMany(new[] { job });
    public void RecordMany(IEnumerable<ConversionJob> jobs)
    {
        lock (_sync)
        {
            foreach (var job in jobs)
            {
                int index = _records.FindIndex(j => j.JobId == job.JobId);
                if (index >= 0) _records[index] = Clone(job); else _records.Add(Clone(job));
            }
            while (_records.Count > 100)
            {
                int oldest = _records.FindIndex(j => j.Status is not (JobStatus.Pending or JobStatus.Processing));
                if (oldest < 0) break;
                _records.RemoveAt(oldest);
            }
            Save();
        }
        Changed?.Invoke();
    }
    public void SetPersistence(bool enabled)
    {
        lock (_sync) { _persist = enabled; if (enabled) Save(); else DeleteSaved(); }
        Changed?.Invoke();
    }
    public void ClearCompleted()
    {
        lock (_sync) { _records.RemoveAll(j => j.Status is not (JobStatus.Pending or JobStatus.Processing)); Save(); }
        Changed?.Invoke();
    }
    private void Save()
    {
        if (!_persist) return;
        string temporary = _file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            File.WriteAllText(temporary, JsonSerializer.Serialize(_records));
            File.Move(temporary, _file, true); LastError = null;
        }
        catch { LastError = "Activity is available for this session, but could not be saved."; }
        finally { try { File.Delete(temporary); } catch { } }
    }
    private void DeleteSaved()
    {
        try { File.Delete(_file); LastError = null; }
        catch { LastError = "The saved activity file could not be removed."; }
    }
    private static ConversionJob Clone(ConversionJob j) => new()
    {
        JobId = j.JobId, RetryOfJobId = j.RetryOfJobId, SourceFilePath = j.SourceFilePath,
        SourceFilePaths = j.SourceFilePaths.ToArray(), OutputDirectory = j.OutputDirectory,
        Target = j.Target.Copy(), Status = j.Status, Progress = j.Progress, OutputPath = j.OutputPath,
        ErrorMessage = j.ErrorMessage, WarningMessage = j.WarningMessage, CreatedAt = j.CreatedAt, CompletedAt = j.CompletedAt
    };
}

