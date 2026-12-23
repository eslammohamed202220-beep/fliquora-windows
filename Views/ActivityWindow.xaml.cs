using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Fliquora.Core.Models;
using Fliquora.Core.Services;
using Fliquora.Desktop.UI;

namespace Fliquora.Desktop.Views;

public partial class ActivityWindow : Window
{
    private readonly JobQueueService _queue;
    private readonly ActivityStore _store;
    private readonly Func<AppSettings> _preferences;
    private readonly ObservableCollection<ActivityRow> _rows = new();
    private readonly HashSet<string> _retrying = new();
    private int _refreshPending;
    private bool _shutdown;
    public ActivityWindow(JobQueueService queue, ActivityStore store, Func<AppSettings> preferences)
    {
        InitializeComponent(); WindowFinish.Attach(this);
        _queue = queue; _store = store; _preferences = preferences;
        JobList.ItemsSource = _rows;
        queue.JobUpdated += OnProgress;
        store.Changed += ScheduleRefresh;
        IsVisibleChanged += (_, _) => { if (IsVisible) Refresh(); };
        Closing += (_, e) => { if (!_shutdown) { e.Cancel = true; Hide(); } };
        Closed += (_, _) => { queue.JobUpdated -= OnProgress; store.Changed -= ScheduleRefresh; };
    }
    public void Shutdown() { _shutdown = true; Close(); }
    private void OnProgress(ConversionJob _) => ScheduleRefresh();
    private void ScheduleRefresh()
    {
        if (Interlocked.Exchange(ref _refreshPending, 1) != 0 || Dispatcher.HasShutdownStarted) return;
        Dispatcher.BeginInvoke(new Action(() => { Interlocked.Exchange(ref _refreshPending, 0); if (IsVisible) Refresh(); }));
    }
    private void Filter_Changed(object sender, RoutedEventArgs e) { if (_store != null) Refresh(); }
    private void Refresh()
    {
        var live = _queue.State.GetAllJobs().ToDictionary(j => j.JobId);
        var jobs = _store.Snapshot().Select(j => live.GetValueOrDefault(j.JobId) ?? j).ToArray();
        int active = jobs.Count(j => j.Status is JobStatus.Pending or JobStatus.Processing);
        var retried = jobs.Where(j => j.RetryOfJobId != null).Select(j => j.RetryOfJobId!).ToHashSet();
        int attention = jobs.Count(j => j.Status is JobStatus.Failed or JobStatus.Cancelled && !retried.Contains(j.JobId));
        SummaryText.Text = $"{active} active · {jobs.Count(j => j.Status == JobStatus.Completed)} completed · {attention} need attention";
        CancelAllButton.IsEnabled = active > 0;
        string search = SearchBox.Text.Trim(); int filter = FilterBox.SelectedIndex;
        var visible = jobs.Where(j => (filter switch
        {
            1 => j.Status is JobStatus.Pending or JobStatus.Processing,
            2 => j.Status is JobStatus.Failed or JobStatus.Cancelled && !retried.Contains(j.JobId),
            3 => j.Status == JobStatus.Completed, _ => true
        }) && (search.Length == 0 || j.SourceFileName.Contains(search, StringComparison.OrdinalIgnoreCase) || j.Target.Name.Contains(search, StringComparison.OrdinalIgnoreCase))).ToArray();
        var ids = visible.Select(j => j.JobId).ToHashSet();
        foreach (var row in _rows.Where(r => !ids.Contains(r.Job.JobId)).ToArray()) _rows.Remove(row);
        for (int i = 0; i < visible.Length; i++)
        {
            var job = visible[i]; var row = _rows.FirstOrDefault(r => r.Job.JobId == job.JobId);
            if (row == null) { row = new ActivityRow(job); _rows.Insert(i, row); }
            else if (_rows.IndexOf(row) != i) _rows.Move(_rows.IndexOf(row), i);
            row.Update(job, _retrying.Contains(job.JobId), retried.Contains(job.JobId));
        }
        EmptyPanel.Visibility = visible.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyTitle.Text = jobs.Length == 0 ? "A clear desk. A fresh start." : "Nothing here just yet.";
        EmptyText.Text = jobs.Length == 0 ? "Convert a file and follow its progress here." : "Try a different filter or search.";
        PrivacyText.Text = _store.LastError ?? (_preferences().RememberActivity
            ? "Saved only on this PC · last 100 operations · change in Preferences."
            : "Session only · enable remembered activity in Preferences.");
    }
    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { Hide(); e.Handled = true; }
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { SearchBox.Focus(); SearchBox.SelectAll(); e.Handled = true; }
    }
    private void CancelAll_Click(object sender, RoutedEventArgs e) => _queue.CancelAll();
    private void CancelJob_Click(object sender, RoutedEventArgs e)
    { if ((sender as FrameworkElement)?.DataContext is ActivityRow row) _queue.Cancel(row.Job.JobId); }
    private async void Retry_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not ActivityRow row || !_retrying.Add(row.Job.JobId)) return;
        var job = row.Job;
        try { Refresh(); await _queue.RetryAsync(job); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Could not retry", MessageBoxButton.OK, MessageBoxImage.Information); }
        finally { _retrying.Remove(job.JobId); Refresh(); }
    }
    private void Clear_Click(object sender, RoutedEventArgs e) { _queue.State.Clear(); _store.ClearCompleted(); }
    private void Open_Click(object sender, RoutedEventArgs e) => OpenOutput(sender, false);
    private void Reveal_Click(object sender, RoutedEventArgs e) => OpenOutput(sender, true);
    private void OpenOutput(object sender, bool reveal)
    {
        if ((sender as FrameworkElement)?.DataContext is not ActivityRow row) return;
        string path = row.Job.OutputPath;
        try
        {
            if (!File.Exists(path) && !Directory.Exists(path)) throw new FileNotFoundException("This output has been moved or removed.");
            if (reveal && File.Exists(path))
            {
                var start = new ProcessStartInfo("explorer.exe"); start.ArgumentList.Add("/select," + path); Process.Start(start);
            }
            else Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Output unavailable", MessageBoxButton.OK, MessageBoxImage.Information); }
    }
}

public sealed class ActivityRow : INotifyPropertyChanged
{
    public ConversionJob Job { get; private set; }
    private bool _retrying;
    private bool _wasRetried;
    public ActivityRow(ConversionJob job) => Job = job;
    public void Update(ConversionJob job, bool retrying, bool wasRetried = false) { Job = job; _retrying = retrying; _wasRetried = wasRetried; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null)); }
    public event PropertyChangedEventHandler? PropertyChanged;
    private bool Active => Job.Status is JobStatus.Pending or JobStatus.Processing;
    public string FileName => Job.SourceFilePaths.Count > 1 ? $"{Job.SourceFileName} + {Job.SourceFilePaths.Count - 1} more" : Job.SourceFileName;
    public string SourcePath => string.Join(Environment.NewLine, Job.SourceFilePaths);
    public string Subtitle => Job.Target.Name + (Job.RetryOfJobId == null ? "" : " · retried");
    public string StatusLabel => _wasRetried ? "Retried" : Job.Status switch { JobStatus.Pending => "Queued", JobStatus.Processing => $"{Percent:0}%", JobStatus.Completed => "Ready", JobStatus.Failed => "Needs attention", _ => "Cancelled" };
    public string Glyph => Job.Status switch { JobStatus.Completed => "check", JobStatus.Failed => "error", JobStatus.Cancelled => "close", _ => "convert" };
    public double Percent => Job.Progress * 100;
    public string Detail => Job.Status == JobStatus.Completed ? (Job.WarningMessage.Length > 0 ? Job.WarningMessage + Environment.NewLine : "") + Job.OutputPath : Job.Status == JobStatus.Cancelled && Job.ErrorMessage.Length == 0 ? "Cancelled. Original files are preserved." : Job.ErrorMessage;
    public string When => Job.CreatedAt.ToLocalTime().ToString("dd MMM · HH:mm");
    public bool CanRetry => !_retrying;
    public Visibility ActiveVisibility => Active ? Visibility.Visible : Visibility.Collapsed;
    public Visibility RetryVisibility => Job.Status is JobStatus.Failed or JobStatus.Cancelled && !_wasRetried ? Visibility.Visible : Visibility.Collapsed;
    public Visibility OutputVisibility => Job.Status == JobStatus.Completed && Job.OutputPath.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility DetailVisibility => Detail.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    public string CancelName => "Cancel " + FileName;
    public string RetryName => "Retry " + FileName;
    public string OpenName => "Open output for " + FileName;
    public string RevealName => "Show output for " + FileName + " in folder";
}

