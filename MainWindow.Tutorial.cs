using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ImageMagick;
using ImageMagick.Drawing;
using Fliquora.Core.Models;
using Fliquora.Core.Services;
using Fliquora.Desktop.UI;
using Fliquora.Desktop.Views;

namespace Fliquora.Desktop;

public partial class MainWindow
{
    private LiveWheelGuideWindow? _practiceCoach;
    private string? _practiceDirectory, _practiceSource;
    private CancellationTokenSource? _practiceStop;
    private Task<IReadOnlyList<ConversionJob>>? _practiceJob;
    private JobQueueService? _practiceQueue;
    private bool _practiceDemo;
    internal LiveWheelGuideWindow? PracticeCoach => _practiceCoach;
    internal string? PracticeSource => _practiceSource;
    internal Task<IReadOnlyList<ConversionJob>>? PracticeJob => _practiceJob;
    internal async Task StartPracticeAsync(bool autoPlay)
    {
        if (_practiceCoach != null) { _practiceCoach.Activate(); return; }
        if (GetUpdateBlockReason() != null) { OpenActivity(); return; }
        string directory = Path.Combine(Path.GetTempPath(), "FliquoraPractice", Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(directory); string source = Path.Combine(directory, "Practice photo.png");
            await Task.Run(() =>
            {
                using var image = new MagickImage("gradient:#123f49-#00a396", 720, 480);
                image.Draw(new Drawables().FillColor(MagickColors.White).RoundRectangle(65, 70, 655, 410, 28, 28)
                    .FillColor(new MagickColor("#e5f6f2")).Rectangle(95, 100, 625, 330)
                    .FillColor(new MagickColor("#e3b56a")).Circle(515, 165, 515, 120)
                    .FillColor(new MagickColor("#00887d")).Polygon(new PointD(95, 330), new PointD(270, 150), new PointD(445, 330))
                    .FillColor(new MagickColor("#13606c")).Polygon(new PointD(300, 330), new PointD(475, 210), new PointD(625, 330)));
                image.Write(source, MagickFormat.Png);
            });
            _practiceDirectory = directory; _practiceSource = source; _practiceStop = new();
            _practiceQueue = new JobQueueService(maxConcurrency: 1);
            var coach = new LiveWheelGuideWindow(source, _settingsService.Settings.ModifierKeyConversion); _practiceCoach = coach;
            coach.ShowWheelRequested += ShowPracticeWheel;
            coach.WatchRequested += async () => await DemonstratePracticeAsync();
            coach.UseOwnFilesRequested += () => { EndPractice(); OpenFiles(Array.Empty<string>()); PickFiles_Click(this, new RoutedEventArgs()); };
            coach.ActionsRequested += () => { EndPractice(); Hide(); OpenWorkflows(); };
            coach.Closed += (_, _) => { if (_practiceCoach == coach) EndPractice(); };
            ShowPracticeWheel(); if (!autoPlay) coach.Reset(_settingsService.Settings.ModifierKeyConversion);
            coach.Show(); ScreenPlacement.PlacePractice(this, coach, RootLayout); coach.Activate();
            if (autoPlay) await DemonstratePracticeAsync();
        }
        catch (Exception ex) { EndPractice(); DeletePractice(directory); if (_preview) throw; MessageBox.Show("The practice file could not be prepared.\n" + ex.Message, "Fliquora"); }
    }
    private void ShowPracticeWheel()
    {
        if (_practiceSource == null || _practiceCoach == null) return;
        _currentWheelType = WheelType.Conversions; _page = 0; BuildWheel(new[] { _practiceSource });
        int index = _allTargets.FindIndex(t => t.Id == "webp"); if (index >= 0) { _page = index / PageSize; BuildWheel(new[] { _practiceSource }); }
        _activationGuard = false; WheelHeader.IsEnabled = WheelTabs.IsEnabled = false; if (!IsVisible) Show();
        if (_practiceCoach.IsVisible) ScreenPlacement.PlacePractice(this, _practiceCoach, RootLayout);
        _practiceCoach.WheelReady(); ContextTitle.Text = "Practice with a real sample"; BottomStatus.Text = "Drop the sample on WebP · your own files are untouched";
    }
    private async Task DemonstratePracticeAsync()
    {
        if (_practiceDemo || _practiceCoach == null || _operationRunning) return;
        var coach = _practiceCoach; var stop = _practiceStop!; _practiceDemo = true; WheelHeader.IsEnabled = WheelTabs.IsEnabled = false;
        try
        {
            ShowPracticeWheel(); coach.Showing("1. Drag a photo and tap your shortcut", "This is your real Fliquora wheel. In Explorer, start dragging first, then tap your shortcut and release the key.");
            await Task.Delay(1400, stop.Token);
            int index = _targets.FindIndex(t => t.Id == "webp"); if (index < 0) throw new InvalidOperationException("WebP is not available for the practice image.");
            coach.Showing("2. Move onto WebP", "Watch the action highlight. Releasing the mouse on an action starts it.");
            GuideLayer.Visibility = Visibility.Visible;
            var center = Fliquora.Core.Geometry.FliquoraMath.GetLabelCenter(index, _targets.Count);
            Point end = WheelSurface.TranslatePoint(new Point(WheelCanvasCenter + center.X * WheelScale, WheelCanvasCenter + center.Y * WheelScale), RootLayout);
            GuidePointer.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(75, end.X, TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? 1000 : 1)));
            GuidePointer.BeginAnimation(Canvas.TopProperty, new DoubleAnimation(155, end.Y, TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? 1000 : 1)));
            await Task.Delay(1100, stop.Token); SetHover(index, true); await Task.Delay(800, stop.Token);
            GuideLayer.Visibility = Visibility.Collapsed;
            await ConvertPracticeAsync();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { coach.Failed(ex.Message); }
        finally { if (_practiceCoach == coach) { _practiceDemo = false; GuideLayer.Visibility = Visibility.Collapsed; } }
    }
    private async Task ConvertPracticeAsync()
    {
        if (_practiceCoach == null || _practiceSource == null || _operationRunning) return;
        var coach = _practiceCoach; _operationRunning = true;
        try
        {
            coach.Showing("Converting the sample…", "The normal conversion engine is creating a WebP copy on this PC.");
            // Same real processing queue/engine, isolated so user output preferences and Activity are untouched.
            _practiceJob = _practiceQueue!.EnqueueBatchAsync(new[] { _practiceSource }, new("webp", "WebP", "Convert to WebP"));
            var job = (await _practiceJob).Single();
            if (job.Status != JobStatus.Completed) throw new IOException(job.ErrorMessage);
            if (_practiceCoach != coach) return;
            coach.Completed(job.OutputPath); ContextTitle.Text = "Your WebP copy is ready"; BottomStatus.Text = "Original PNG kept · open the result beside the wheel";
        }
        catch (Exception ex) { if (_practiceCoach == coach) coach.Failed(ex.Message); }
        finally { _operationRunning = false; }
    }
    private void EndPractice()
    {
        var coach = _practiceCoach; _practiceCoach = null; _practiceStop?.Cancel(); _practiceStop?.Dispose(); _practiceStop = null;
        _practiceDemo = false;
        var directory = _practiceDirectory; _practiceDirectory = _practiceSource = null;
        if (coach?.IsVisible == true) coach.Close();
        GuideLayer.Visibility = Visibility.Collapsed; GuidePointer.BeginAnimation(Canvas.LeftProperty, null); GuidePointer.BeginAnimation(Canvas.TopProperty, null);
        WheelHeader.IsEnabled = WheelTabs.IsEnabled = true; RootLayout.LayoutTransform = Transform.Identity; RootLayout.Width = RootLayout.Height = double.NaN; Width = 464; Height = 568;
        if (directory != null)
        {
            var pending = _practiceJob; _practiceJob = null; _practiceQueue = null;
            if (pending is { IsCompleted: false }) _ = pending.ContinueWith(_ => DeletePractice(directory), TaskScheduler.Default);
            else _ = Task.Run(() => DeletePractice(directory));
        }
        BuildWheel(Array.Empty<string>()); Hide();
    }
    private static void DeletePractice(string directory)
    {
        string boundary = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "FliquoraPractice")) + Path.DirectorySeparatorChar;
        string absolute = Path.GetFullPath(directory);
        if (!absolute.StartsWith(boundary, StringComparison.OrdinalIgnoreCase) || !Guid.TryParseExact(Path.GetFileName(absolute), "N", out _)) return;
        for (int attempt = 0; ; attempt++)
        {
            try { if (Directory.Exists(absolute) && (File.GetAttributes(absolute) & FileAttributes.ReparsePoint) == 0) Directory.Delete(absolute, true); return; }
            catch (IOException ex) when ((ex.HResult & 0xffff) is 32 or 33 && attempt < 15) { Thread.Sleep(100); }
            catch (IOException) { return; } catch (UnauthorizedAccessException) { return; }
        }
    }
}
