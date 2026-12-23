using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Fliquora.Core.Services;

namespace Fliquora.Desktop;

public partial class App : Application
{
    private SingleInstanceService? _instance;
    private readonly List<string> _pendingFiles = new();
    private DispatcherTimer? _launchTimer;
    private string[] _initialFiles = Array.Empty<string>();
    private readonly DateTime _startedAt = DateTime.UtcNow;
    private static readonly string LogFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Fliquora", "crash.log");

    protected override void OnStartup(StartupEventArgs e)
    {
        if(e.Args.Length==2&&e.Args[0]=="--office-worker")
        {Shutdown(Interop.OfficeWorker.Run(e.Args[1]));return;}
        if (!e.Args.Contains("--preview"))
        {
            _instance = new SingleInstanceService();
            try
            {
                if (!_instance.Start(e.Args, args => Dispatcher.BeginInvoke(new Action(() => QueueOpen(args))),
                    () => Dispatcher.Invoke(() => MainWindow is Fliquora.Desktop.MainWindow window
                        ? window.GetUpdateBlockReason() : "Fliquora is starting. Wait a moment, then try again.")))
                { Shutdown(); return; }
            }
            catch (Exception ex)
            { MessageBox.Show("Fliquora is already running. Open it from the system tray.\n\n" + ex.Message, "Fliquora"); Shutdown(); return; }
        }
        base.OnStartup(e);
        _initialFiles = e.Args.Where(File.Exists).ToArray();
        LogTrace("App.OnStartup called");

        Exit += (s, args) =>
        {
            LogTrace($"App.Exit called with ExitCode={args.ApplicationExitCode}");
        };

        AppDomain.CurrentDomain.UnhandledException += (s, args) =>
        {
            LogCrash("AppDomain.UnhandledException", args.ExceptionObject as Exception);
        };

        DispatcherUnhandledException += (s, args) =>
        {
            LogCrash("DispatcherUnhandledException", args.Exception);
            args.Handled = true;
            MessageBox.Show($"Fliquora encountered an unexpected error and must close.\n\n{args.Exception.Message}\n\nDiagnostic log: {LogFile}",
                "Fliquora error", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        };
    }

    private void QueueOpen(string[] args)
    {
        if (args.Contains("--print"))
        { if (MainWindow is Fliquora.Desktop.MainWindow window) window.ShowPrint(args.Where(File.Exists)); return; }
        if (args.Contains("--shutdown-if-idle"))
        { if (MainWindow is Fliquora.Desktop.MainWindow window) window.ShutdownIfIdle(); return; }
        if (args.Contains("--activity"))
        { if (MainWindow is Fliquora.Desktop.MainWindow window) window.ShowActivity(); return; }
        if (args.Contains("--guide"))
        { if (MainWindow is Fliquora.Desktop.MainWindow window) window.OpenGuide(); return; }
        if (args.Contains("--tour"))
        { if (MainWindow is Fliquora.Desktop.MainWindow window) _ = window.StartPracticeAsync(true); return; }
        if (_launchTimer == null && DateTime.UtcNow - _startedAt < TimeSpan.FromSeconds(2)) _pendingFiles.AddRange(_initialFiles);
        _initialFiles = Array.Empty<string>();
        _pendingFiles.AddRange(args.Where(File.Exists));
        if (_launchTimer == null)
        {
            _launchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            _launchTimer.Tick += (_, _) =>
            {
                _launchTimer.Stop();
                if (MainWindow is Fliquora.Desktop.MainWindow window) window.OpenFiles(_pendingFiles.ToArray());
                _pendingFiles.Clear();
            };
        }
        _launchTimer.Stop(); _launchTimer.Start();
    }

    protected override void OnExit(ExitEventArgs e) { _launchTimer?.Stop(); _instance?.Dispose(); base.OnExit(e); }

    public static void LogCrash(string source, Exception? ex)
    {
        try
        {
            string dir = Path.GetDirectoryName(LogFile)!;
            Directory.CreateDirectory(dir);
            File.AppendAllText(LogFile, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{source}] {ex?.ToString()}{Environment.NewLine}");
        }
        catch { }
    }

    [System.Diagnostics.Conditional("DEBUG")]
    public static void LogTrace(string message)
    {
        try
        {
            string dir = Path.GetDirectoryName(LogFile)!;
            Directory.CreateDirectory(dir);
            File.AppendAllText(LogFile, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [Trace] {message}{Environment.NewLine}");
        }
        catch { }
    }
}


