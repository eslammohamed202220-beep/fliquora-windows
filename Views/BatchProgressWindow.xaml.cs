using System.IO;
using System.Windows;
using Fliquora.Core.Models;
using Fliquora.Core.Services;
using Fliquora.Desktop.UI;
using VectorIcon = Fliquora.Desktop.UI.Icon;

namespace Fliquora.Desktop.Views;
public partial class BatchProgressWindow : Window
{
    private readonly JobQueueService _queue;
    private string? _lastOutput;
    private string _details = "";
    private bool _running;
    private int _version;
    private bool _dismissed;
    private readonly Func<AppSettings> _preferences;
    public event Action? ActivityRequested;
    private IReadOnlyList<ConversionJob> _batch = Array.Empty<ConversionJob>();
    public BatchProgressWindow(JobQueueService queue, Func<AppSettings> preferences)
    {
        InitializeComponent(); Style = (Style)FindResource(typeof(Window)); _queue = queue; _preferences = preferences;
        if (Environment.GetCommandLineArgs().Contains("--preview")) ShowInTaskbar = true;
        Left = SystemParameters.WorkArea.Right - Width - 16; Top = SystemParameters.WorkArea.Bottom - Height - 16;
        queue.BatchStarted += jobs => Dispatcher.Invoke(() =>
        {
            _batch = _running ? _batch.Concat(jobs).ToArray() : jobs;
            _version++; _running = true; _dismissed = false; CancelButton.Visibility = Visibility.Visible;
        });
        queue.JobStarted += job => Dispatcher.Invoke(() =>
        {
            _running = true; _lastOutput = null; OpenResultButton.IsEnabled = ShowFolderButton.IsEnabled = false;
            DetailsButton.Visibility = Visibility.Collapsed; StatusGlyph.Kind = "convert"; StatusGlyph.SetResourceReference(VectorIcon.StrokeProperty, "AccentBrush");
            StatusTitle.Text = job.Target.Name; CurrentFileText.Text = job.SourceFilePaths.Count > 1 ? $"{job.SourceFilePaths.Count} files → one {(job.Target.Id=="zip"?"ZIP":"PDF")}" : job.SourceFileName;
            DetailText.Text = _batch.Count > 1 ? $"{_batch.Count} files in this batch · originals preserved" : "Working locally · originals preserved";
            UpdateProgress();
            if (!IsVisible && !_dismissed && _preferences().ShowProgressPanel) Show();
        });
        queue.JobUpdated += _ => Dispatcher.Invoke(UpdateProgress);
        queue.JobFinished += _ => Dispatcher.Invoke(UpdateProgress);
        queue.BatchCompleted += OnCompleted;
    }
    private void UpdateProgress()
    {
        if (_running && _batch.Count > 0)
        {
            ProgressBar.Value = 100 * _batch.Average(j => j.Status is JobStatus.Completed or JobStatus.Failed or JobStatus.Cancelled ? 1 : j.Progress);
            int done = _batch.Count(j => j.Status is not (JobStatus.Pending or JobStatus.Processing));
            if (_batch.Count > 1) DetailText.Text = $"{done} of {_batch.Count} finished · originals preserved";
        }
    }
    private async void OnCompleted(IReadOnlyList<ConversionJob> jobs)
    {
        int version = 0; bool keep = false;
        Dispatcher.Invoke(() =>
        {
            if (_batch.Any(j => j.Status is JobStatus.Pending or JobStatus.Processing)) { UpdateProgress(); keep = true; return; }
            jobs = _batch;
            _running = false; version = _version;
            CancelButton.Visibility = Visibility.Collapsed;
            var successful = jobs.Where(j => j.Status == JobStatus.Completed).ToList();
            var failures = jobs.Where(j => j.Status == JobStatus.Failed).ToList();
            var warnings = successful.Where(j => j.WarningMessage.Length > 0).ToList();
            int cancelled = jobs.Count(j => j.Status == JobStatus.Cancelled);
            keep = failures.Count > 0 || cancelled > 0 || warnings.Count > 0;
            StatusGlyph.Kind = failures.Count > 0 ? "error" : cancelled > 0 ? "close" : "check";
            StatusGlyph.SetResourceReference(VectorIcon.StrokeProperty, failures.Count > 0 ? "ErrorBrush" : "SuccessBrush");
            StatusTitle.Text = failures.Count > 0 ? failures.Count == 1 ? "1 operation needs attention" : $"{failures.Count} operations need attention" : cancelled > 0 ? "Operation cancelled" : successful.Count == 1 ? "Your file is ready" : $"{successful.Count} files ready";
            if (successful.Count > 0)
            {
                _lastOutput = successful.Count == 1 ? successful[0].OutputPath : Path.GetDirectoryName(successful[0].OutputPath);
                CurrentFileText.Text = Path.GetFileName(_lastOutput); CurrentFileText.ToolTip = _lastOutput;
                DetailText.Text = _lastOutput != null && File.Exists(_lastOutput) ? FileDetails.Size(new FileInfo(_lastOutput).Length) + " · originals preserved" : $"{successful.Count} completed · originals preserved";
                OpenResultButton.IsEnabled = ShowFolderButton.IsEnabled = true;
            }
            if (failures.Count > 0)
            {
                CurrentFileText.Text = failures[0].SourceFileName;
                DetailText.Text = failures[0].ErrorMessage; DetailText.ToolTip = DetailText.Text;
                _details = string.Join(Environment.NewLine + Environment.NewLine, failures.Select(j => j.SourceFileName + Environment.NewLine + j.ErrorMessage)); DetailsButton.Visibility = Visibility.Visible;
            }
            else if (cancelled > 0) DetailText.Text = "Original files are unchanged.";
            else if (warnings.Count > 0)
            {
                StatusTitle.Text = "Ready · review recommended";
                DetailText.Text = warnings[0].WarningMessage; DetailText.ToolTip = DetailText.Text;
                _details = string.Join(Environment.NewLine + Environment.NewLine, warnings.Select(j => j.SourceFileName + Environment.NewLine + j.WarningMessage));
                DetailsButton.Visibility = Visibility.Visible;
            }
            ProgressBar.Value = failures.Count > 0 || cancelled > 0 ? 0 : 100;
        });
        if (keep) return;
        await Task.Delay(10000);
        Dispatcher.Invoke(() => { if (_version == version && !IsMouseOver && !IsActive) Hide(); });
    }
    private void OpenResult_Click(object sender, RoutedEventArgs e) => Open(_lastOutput);
    private void ShowFolder_Click(object sender, RoutedEventArgs e)
    {
        if (_lastOutput == null) return;
        try { if (Directory.Exists(_lastOutput)) Open(_lastOutput); else System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{_lastOutput}\""); }
        catch (Exception ex) { DetailText.Text = ex.Message; }
    }
    private void Open(string? path)
    {
        if (path == null) return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception ex) { DetailText.Text = ex.Message; DetailText.ToolTip = ex.Message; }
    }
    private void Details_Click(object sender, RoutedEventArgs e) => MessageBox.Show(_details, "Operation details", MessageBoxButton.OK, MessageBoxImage.Information);
    private void Cancel_Click(object sender, RoutedEventArgs e) { if (_running) _queue.CancelAll(); }
    private void Dismiss_Click(object sender, RoutedEventArgs e) { _dismissed = true; _version++; Hide(); }
    private void Activity_Click(object sender, RoutedEventArgs e) => ActivityRequested?.Invoke();
}

