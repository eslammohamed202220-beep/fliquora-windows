using System.Collections.Concurrent;
using System.IO;
using System.Text.Json;
using System.Threading.Channels;
using Fliquora.Core.Models;

namespace Fliquora.Core.Services;

public sealed record WatchFolderStatus(string RuleId, string Name, int Pending, bool Running, string Message);

/// <summary>Event-driven local folder workflows, bounded readiness checks and a durable completion journal.</summary>
public sealed class WatchFolderService : IDisposable
{
    private readonly JobQueueService _queue;
    private readonly string _journalFile;
    private readonly object _gate = new();
    private readonly Dictionary<string, Session> _sessions = new();
    private Dictionary<string, Dictionary<string, string>> _journal = new();
    private readonly ConcurrentDictionary<string, WatchFolderStatus> _status = new();
    private bool _disposed;
    public event Action? StatusChanged;
    public IReadOnlyList<WatchFolderStatus> Status => _status.Values.OrderBy(s => s.Name).ToArray();

    public WatchFolderService(JobQueueService queue, string? stateDirectory = null)
    {
        _queue = queue;
        _journalFile = Path.Combine(stateDirectory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Fliquora"), "watch-journal.json");
        try { if (File.Exists(_journalFile)) _journal = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(File.ReadAllText(_journalFile)) ?? new(); } catch (JsonException) { } catch (IOException) { }
    }
    public static bool IsInside(string candidate, string directory)
    {
        string root = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string path = Path.GetFullPath(candidate).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return path.Equals(root, StringComparison.OrdinalIgnoreCase) || path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
    public static void ValidateRule(WatchFolderRule rule, bool requireInput = true)
    {
        if (!Guid.TryParseExact(rule.Id, "N", out _) || string.IsNullOrWhiteSpace(rule.Name) || rule.Name.Length > 60) throw new ArgumentException("Choose a folder workflow name of 1–60 characters.");
        if (!Path.IsPathFullyQualified(rule.InputDirectory) || !Path.IsPathFullyQualified(rule.OutputDirectory)) throw new ArgumentException("Choose absolute input and output folders.");
        if (Path.GetFullPath(rule.InputDirectory).TrimEnd('\\', '/').Equals(Path.GetPathRoot(rule.InputDirectory)?.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Choose a folder, not an entire drive root.");
        if (rule.InputDirectory.StartsWith(@"\\") || rule.OutputDirectory.StartsWith(@"\\")) throw new ArgumentException("Folder automation supports local folders, not network shares.");
        if (IsInside(rule.OutputDirectory, rule.InputDirectory)) throw new ArgumentException("Choose an output folder outside the watched folder to avoid processing loops.");
        if (requireInput && !Directory.Exists(rule.InputDirectory)) throw new DirectoryNotFoundException("The watched folder does not exist.");
        if (Directory.Exists(rule.InputDirectory)) RejectLinks(rule.InputDirectory);
        string existing = rule.OutputDirectory;
        while (!Directory.Exists(existing)) existing = Path.GetDirectoryName(existing) ?? throw new ArgumentException("Choose a valid output folder.");
        RejectLinks(existing);
        var extensions = ParseExtensions(rule.Extensions);
        if (extensions.Count == 0 || extensions.Any(s => s != "*" && (s.Length < 2 || s[0] != '.' || s.Skip(1).Any(c => !char.IsAsciiLetterOrDigit(c))))) throw new ArgumentException("Use extensions such as .jpg,.png,.pdf, or * for all files.");
    }
    private static HashSet<string> ParseExtensions(string text) => text.Split(new[] { ',', ';', ' ' }, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
    private static void RejectLinks(string path)
    {
        for (string? current = Path.GetFullPath(path); current != null; current = Path.GetDirectoryName(current))
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) throw new IOException("Folder automation does not follow linked folders or files.");
    }
    public void Configure(AutomationSettings settings)
    {
        // Every active session owns its rule and composed action snapshot. UI
        // edits cannot change paths or steps underneath a running operation.
        settings = settings.Copy();
        AutomationStore.Validate(settings);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var retained = settings.WatchFolders.Where(r => r.Enabled).Select(r => r.Id).ToHashSet();
            foreach (var id in _sessions.Keys.Where(id => !retained.Contains(id)).ToArray()) { _sessions[id].Dispose(); _sessions.Remove(id); _status.TryRemove(id, out _); }
            foreach (var id in _status.Keys.Where(id => !settings.WatchFolders.Any(r => r.Id == id)).ToArray()) _status.TryRemove(id, out _);
            foreach (var rule in settings.WatchFolders)
            {
                if (!rule.Enabled) { Update(rule, 0, false, "Paused"); continue; }
                try
                {
                    var recipe = FolderActions.Resolve(rule, settings.Recipes);
                    string signature = JsonSerializer.Serialize(rule) + JsonSerializer.Serialize(recipe);
                    if (_sessions.TryGetValue(rule.Id, out var previous)) { if (previous.Signature == signature) continue; previous.Dispose(); _sessions.Remove(rule.Id); }
                    ValidateRule(rule);
                    var session = new Session(this, rule, recipe, signature); _sessions.Add(rule.Id, session);
                    session.Start();
                }
                catch (Exception ex) { Update(rule, 0, false, "Needs attention: " + ex.Message); }
            }
        }
    }
    public void RunPending(string ruleId)
    {
        lock (_gate) if (_sessions.TryGetValue(ruleId, out var session)) session.SignalRun();
    }
    private void Update(WatchFolderRule rule, int pending, bool running, string message)
    {
        _status[rule.Id] = new(rule.Id, rule.Name, pending, running, message); StatusChanged?.Invoke();
    }
    private static string Fingerprint(string path)
    {
        var info = new FileInfo(path); return info.Length + ":" + info.LastWriteTimeUtc.Ticks;
    }
    private string? Known(string rule, string file)
    {
        lock (_gate) return _journal.TryGetValue(rule, out var entries) && entries.TryGetValue(file, out var value) ? value : null;
    }
    private void Remember(string rule, IReadOnlyDictionary<string, string> files)
    {
        lock (_gate)
        {
            if (!_journal.TryGetValue(rule, out var entries)) _journal[rule] = entries = new(StringComparer.OrdinalIgnoreCase);
            foreach (var item in files) entries[item.Key] = item.Value;
            if (entries.Count > 10000) foreach (var key in entries.Keys.Where(p => !File.Exists(p)).ToArray()) entries.Remove(key);
            Directory.CreateDirectory(Path.GetDirectoryName(_journalFile)!);
            string temporary = _journalFile + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(_journal)); File.Move(temporary, _journalFile, true);
        }
    }
    public void Dispose()
    {
        lock (_gate) { if (_disposed) return; _disposed = true; foreach (var s in _sessions.Values) s.Dispose(); _sessions.Clear(); }
    }
    private sealed class Session : IDisposable
    {
        private readonly WatchFolderService _owner;
        private readonly WatchFolderRule _rule;
        private readonly RecipeDefinition _recipe;
        private readonly FileSystemWatcher _watcher;
        private readonly Channel<string> _events = Channel.CreateBounded<string>(new BoundedChannelOptions(2048) { FullMode = BoundedChannelFullMode.Wait, SingleReader = true });
        private readonly HashSet<string> _pending = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _extensions;
        private readonly CancellationTokenSource _stop = new();
        private volatile bool _run;
        private volatile bool _needsRescan;
        public string Signature { get; }
        public Session(WatchFolderService owner, WatchFolderRule rule, RecipeDefinition recipe, string signature)
        {
            Signature = signature;
            _owner = owner; _rule = rule; _recipe = recipe; _extensions = ParseExtensions(rule.Extensions);
            _watcher = new(rule.InputDirectory) { IncludeSubdirectories = rule.IncludeSubdirectories, NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size, InternalBufferSize = 32768 };
            _watcher.Created += (_, e) => Signal(e.FullPath); _watcher.Changed += (_, e) => Signal(e.FullPath); _watcher.Renamed += (_, e) => Signal(e.FullPath);
            _watcher.Error += (_, _) => { _needsRescan = true; Signal(""); };
        }
        public void Start()
        {
            _watcher.EnableRaisingEvents = true;
            _ = Task.Run(Loop);
            Signal("@initial");
        }
        private void Signal(string path) { if (!_stop.IsCancellationRequested && !_events.Writer.TryWrite(path)) _needsRescan = true; }
        public void SignalRun() { _run = true; Signal(""); }
        private IEnumerable<string> Scan()
        {
            var queue = new Queue<string>(); queue.Enqueue(_rule.InputDirectory);
            while (queue.Count > 0)
            {
                _stop.Token.ThrowIfCancellationRequested(); string dir = queue.Dequeue();
                RejectLinks(dir);
                foreach (string file in Directory.EnumerateFiles(dir)) yield return file;
                if (_rule.IncludeSubdirectories) foreach (string child in Directory.EnumerateDirectories(dir)) if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) == 0) queue.Enqueue(child);
            }
        }
        private bool Eligible(string file) => !string.IsNullOrWhiteSpace(file) && File.Exists(file) && IsInside(file, _rule.InputDirectory) && !Path.GetFileName(file).StartsWith('.') && (_extensions.Contains("*") || _extensions.Contains(Path.GetExtension(file)));
        private void Add(string file)
        {
            if (!Eligible(file)) return;
            RejectLinks(file);
            if (_owner.Known(_rule.Id, file) != Fingerprint(file))
            {
                if (_pending.Count >= 1000) throw new InvalidOperationException("The pending limit is 1,000 files. Run a batch before adding more.");
                _pending.Add(file);
            }
        }
        private async Task Loop()
        {
            var ct = _stop.Token;
            try
            {
                while (await _events.Reader.WaitToReadAsync(ct))
                {
                    try
                    {
                        await Task.Delay(600, ct);
                        while (_events.Reader.TryRead(out string? file))
                        {
                            if (file == "@initial")
                            {
                                var existing = Scan().Where(Eligible).Take(10001).ToArray();
                                if (existing.Length > 10000) throw new InvalidOperationException("Start with a folder containing fewer than 10,000 matching files.");
                                bool firstRun = _owner.Known(_rule.Id, "@initialized") == null;
                                if (!_rule.ProcessExisting && firstRun) _owner.Remember(_rule.Id, existing.ToDictionary(f => f, Fingerprint, StringComparer.OrdinalIgnoreCase));
                                _owner.Remember(_rule.Id, new Dictionary<string, string> { ["@initialized"] = "1" });
                                foreach (string item in existing) Add(item);
                            }
                            else Add(file);
                        }
                        if (_needsRescan) { _needsRescan = false; foreach (string file in Scan()) Add(file); }
                        _pending.RemoveWhere(p => !File.Exists(p));
                        if (_pending.Count == 0) { _owner.Update(_rule, 0, false, "Watching · ready for new files"); continue; }
                        if (_rule.ManualBatch && !_run) { _owner.Update(_rule, _pending.Count, false, "Ready · choose Process waiting files when the batch is complete"); continue; }
                        _run = false;
                        var ready = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        foreach (string file in _pending.ToArray())
                        {
                            RejectLinks(file);
                            for (int attempt = 0; attempt < 10; attempt++)
                            {
                                ct.ThrowIfCancellationRequested();
                                string before = Fingerprint(file); await Task.Delay(300, ct);
                                if (before != Fingerprint(file)) continue;
                                try { using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read); ready[file] = before; break; } catch (IOException) { }
                            }
                        }
                        if (ready.Count == 0) { _owner.Update(_rule, _pending.Count, false, "Files are still being written or locked. Choose Process waiting files to retry."); continue; }
                        if (!RecipeCapabilities.Supports(_recipe, ready.Keys)) { _owner.Update(_rule, _pending.Count, false, "These files cannot go through every selected action. Review the action order and file types."); continue; }
                        Directory.CreateDirectory(_rule.OutputDirectory); RejectLinks(_rule.OutputDirectory);
                        _owner.Update(_rule, _pending.Count, true, "Running saved actions · see Activity for progress or cancellation");
                        var jobs = await _owner._queue.EnqueueToFolderAsync(ready.Keys, new("recipe:" + _recipe.Id, _recipe.Name, _recipe.Name, isTool: true) { Recipe = _recipe.Copy() }, _rule.OutputDirectory, ct);
                        ct.ThrowIfCancellationRequested();
                        if (jobs.All(j => j.Status == JobStatus.Completed))
                        {
                            _owner.Remember(_rule.Id, ready);
                            foreach (var file in ready.Keys) _pending.Remove(file);
                            _owner.Update(_rule, _pending.Count, false, "Completed · originals preserved");
                        }
                        else _owner.Update(_rule, _pending.Count, false, jobs.First(j => j.Status != JobStatus.Completed).ErrorMessage is { Length: > 0 } error ? error : "Cancelled. Choose Process waiting files to retry.");
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException) { _owner.Update(_rule, _pending.Count, false, "Needs attention: " + ex.Message); }
                }
            }
            catch (OperationCanceledException) { }
        }
        public void Dispose() { _watcher.Dispose(); _stop.Cancel(); _events.Writer.TryComplete(); }
    }
}
