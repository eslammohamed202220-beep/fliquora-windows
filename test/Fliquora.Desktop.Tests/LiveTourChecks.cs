using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ImageMagick;
using Fliquora.Core.Models;
using Fliquora.Core.Services;

namespace Fliquora.Desktop.Tests;

internal static class LiveTourChecks
{
    public static void Run(string testRoot)
    {
        string profile = Path.Combine(testRoot, "practice-profile"); var settings = new SettingsService(profile); settings.Settings.Theme = "Light";
        settings.Settings.OutputMode = OutputFolderMode.CustomDirectory; settings.Settings.CustomOutputDirectory = Path.Combine(testRoot, "user-custom-output"); settings.Save(updateStartup: false);
        var wheel = new MainWindow(profile, preview: true);
        try
        {
            wheel.Show();
            var tutorial = wheel.StartPracticeAsync(autoPlay: true);
            PumpUntil(() => tutorial.IsCompleted); tutorial.GetAwaiter().GetResult();
            var coach = Assert.IsType<Views.LiveWheelGuideWindow>(wheel.PracticeCoach); Assert.True(coach.IsVisible); Assert.True(wheel.IsVisible);
            Assert.Null(wheel.GetUpdateBlockReason()); // Read-only training does not block an idle update.
            Assert.NotNull(wheel.PracticeJob); var job = Assert.Single(wheel.PracticeJob.Result); Assert.Equal(JobStatus.Completed, job.Status);
            using (var input = new MagickImage(wheel.PracticeSource!)) Assert.Equal(MagickFormat.Png, input.Format);
            using (var converted = new MagickImage(job.OutputPath)) { Assert.Equal(MagickFormat.WebP, converted.Format); Assert.Equal(720u, converted.Width); }
            Assert.Contains(Children<TextBlock>(coach), t => t.Text.Contains("real PNG → WebP conversion"));
            Assert.Contains(Children<Button>(coach), b => b.Content?.ToString() == "Open converted photo" && b.IsVisible);
            var resultButton = Children<Button>(coach).Single(b => b.Content?.ToString() == "Open converted photo");
            var viewport = Children<ScrollViewer>(coach).First(); var resultPoint = resultButton.TranslatePoint(new Point(), viewport);
            Assert.True(resultPoint.Y >= 0 && resultPoint.Y + resultButton.ActualHeight <= viewport.ActualHeight, "The conversion result button must be visible without scrolling.");
            Assert.False(Directory.Exists(settings.Settings.CustomOutputDirectory));
            var dragData = coach.CreateDragData(); Assert.True(dragData.GetDataPresent(DataFormats.FileDrop)); Assert.Equal(new[] { wheel.PracticeSource! }, Assert.IsType<string[]>(dragData.GetData(DataFormats.FileDrop)));
            Snapshot(wheel, "live-practice-wheel"); Snapshot(coach, "live-practice-result");
            var firstJob = wheel.PracticeJob;
            Children<Button>(coach).Single(b => b.Content?.ToString() == "Try dragging it myself").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Snapshot(coach, "live-practice-manual");
            Children<Button>(wheel).Single(b => System.Windows.Automation.AutomationProperties.GetName(b).Contains("webp", StringComparison.OrdinalIgnoreCase)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PumpUntil(() => wheel.PracticeJob != firstJob && wheel.PracticeJob?.IsCompleted == true);
            var manual = Assert.Single(wheel.PracticeJob!.Result); Assert.Equal(JobStatus.Completed, manual.Status); Assert.NotEqual(job.OutputPath, manual.OutputPath); Assert.True(File.Exists(job.OutputPath));
            string sample = wheel.PracticeSource!;
            Children<Button>(coach).Single(b => b.Content?.ToString() == "Finish tour").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Null(wheel.PracticeCoach); Assert.False(wheel.IsVisible); PumpUntil(() => !File.Exists(sample));
            Assert.Equal(464, wheel.Width); Assert.Equal(568, wheel.Height);
        }
        finally
        {
            typeof(MainWindow).GetField("_isExplicitExit", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(wheel, true); wheel.Close();
        }
    }
    private static void PumpUntil(Func<bool> condition)
    {
        var frame = new DispatcherFrame(); var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) }; var deadline = DateTime.UtcNow.AddSeconds(15);
        timer.Tick += (_, _) => { if (condition() || DateTime.UtcNow >= deadline) frame.Continue = false; }; timer.Start(); Dispatcher.PushFrame(frame); timer.Stop(); Assert.True(condition(), "Live practice did not finish.");
    }
    private static void Snapshot(Window window, string name)
    {
        string? directory = Environment.GetEnvironmentVariable("FLIQUORA_UI_QA_DIR"); if (directory == null) return; Directory.CreateDirectory(directory); window.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight), 96, 96, PixelFormats.Pbgra32); bitmap.Render(window);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using var file = File.Create(Path.Combine(directory, name + ".png")); encoder.Save(file);
    }
    private static IEnumerable<T> Children<T>(DependencyObject root) where T : DependencyObject
    { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) { var child = VisualTreeHelper.GetChild(root, i); if (child is T match) yield return match; foreach (var nested in Children<T>(child)) yield return nested; } }
}
