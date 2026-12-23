using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using Fliquora.Core.Models;
using Fliquora.Core.Services;
using Fliquora.Desktop.Views;

namespace Fliquora.Desktop.Tests;

public class ActivityRenderingTests
{
    [Fact]
    public async Task Activity_Realizes_Completed_Failed_And_Active_Job_Templates()
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(System.Windows.Threading.Dispatcher.CurrentDispatcher));
            Application? app = null; ActivityWindow? window = null;
            try
            {
                app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Fliquora;component/Themes/Design.xaml") });
                var store = new ActivityStore(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "FliquoraDesktop_" + Guid.NewGuid().ToString("N")));
                foreach (var status in new[] { JobStatus.Completed, JobStatus.Failed, JobStatus.Processing })
                    store.Record(new ConversionJob { Status = status, SourceFilePath = status + ".png", Target = new WheelTarget("jpg", "JPG", "Convert to JPEG"), ErrorMessage = status == JobStatus.Failed ? "Synthetic error" : "", Progress = 0.5 });
                window = new ActivityWindow(new JobQueueService(), store, () => new AppSettings()) { ShowActivated = false, ShowInTaskbar = false };
                window.Show(); window.UpdateLayout();
                var list = (ListBox)window.FindName("JobList");
                Assert.Equal(3, list.Items.Count);
                for (int i = 0; i < list.Items.Count; i++)
                {
                    var item = Assert.IsType<ListBoxItem>(list.ItemContainerGenerator.ContainerFromIndex(i));
                    item.ApplyTemplate(); item.UpdateLayout();
                    Assert.NotEmpty(Descendants<ProgressBar>(item));
                    Assert.Contains(Descendants<TextBlock>(item), text => text.Text == "Convert to JPEG");
                }
                var preferences = new SettingsService(System.IO.Path.Combine(System.IO.Path.GetTempPath(),"FliquoraShortcutUI_"+Guid.NewGuid().ToString("N")));
                preferences.Settings.ModifierKeyConversion="Ctrl+K";preferences.Settings.ModifierKeyTools="Disabled";preferences.Settings.ModifierKeyActions="Disabled";
                var settingsWindow=new SettingsWindow(preferences);
                settingsWindow.Show();settingsWindow.UpdateLayout();
                Assert.InRange(settingsWindow.ActualHeight,1,620);
                Assert.InRange(settingsWindow.ActualWidth,1,720);
                var tabs=(TabControl)settingsWindow.FindName("SettingsTabs");Assert.Equal(4,tabs.Items.Count);
                void SaveSettingsPreview(string name)
                {
                    string? directory=Environment.GetEnvironmentVariable("FLIQUORA_UI_QA_DIR");if(string.IsNullOrEmpty(directory))return;
                    System.IO.Directory.CreateDirectory(directory);
                    var image=new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(settingsWindow.ActualWidth),(int)Math.Ceiling(settingsWindow.ActualHeight),96,96,PixelFormats.Pbgra32);
                    image.Render(settingsWindow);var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
                    using var stream=System.IO.File.Create(System.IO.Path.Combine(directory,name+".png"));encoder.Save(stream);
                }
                Fliquora.Desktop.UI.ThemeService.Apply("Light");settingsWindow.UpdateLayout();SaveSettingsPreview("general");
                tabs.SelectedItem=settingsWindow.FindName("ShortcutsTab");settingsWindow.UpdateLayout();SaveSettingsPreview("shortcuts");
                var convert=(ComboBox)settingsWindow.FindName("ModConvertCombo");
                var tools=(ComboBox)settingsWindow.FindName("ModToolsCombo");
                var actions=(ComboBox)settingsWindow.FindName("ModActionsCombo");
                var save=(Button)settingsWindow.FindName("SaveButton");
                double normalHeight=settingsWindow.Height;
                settingsWindow.Height=Math.Min(460,normalHeight);settingsWindow.UpdateLayout();
                foreach(TabItem tab in tabs.Items)
                {
                    tabs.SelectedItem=tab;settingsWindow.UpdateLayout();
                    var scroll=Assert.Single(Descendants<ScrollViewer>(tabs),s=>s.Content is Border or StackPanel);
                    Assert.True(scroll.ViewportHeight>80);
                    var position=save.TranslatePoint(new Point(0,0),settingsWindow);
                    Assert.True(position.Y>=0&&position.Y+save.ActualHeight<=settingsWindow.ActualHeight);
                    Assert.InRange(scroll.HorizontalOffset,0,0);
                }
                tabs.SelectedItem=settingsWindow.FindName("ShortcutsTab");
                settingsWindow.Height=normalHeight;settingsWindow.UpdateLayout();
                Assert.Equal("Ctrl+K",((ComboBoxItem)convert.SelectedItem).Content);
                Assert.True(save.IsEnabled); // Multiple disabled wheels are valid.
                convert.SelectedItem=convert.Items.Cast<ComboBoxItem>().Single(item=>item.Content.ToString()=="F6");
                tools.SelectedItem=tools.Items.Cast<ComboBoxItem>().Single(item=>item.Content.ToString()=="F6");
                Assert.False(save.IsEnabled);
                Assert.Contains("different shortcut",((TextBlock)settingsWindow.FindName("ShortcutFeedback")).Text);
                foreach(var box in new[]{convert,tools,actions})
                    box.SelectedItem=box.Items.Cast<ComboBoxItem>().Single(item=>item.Content.ToString()=="Disabled");
                Assert.True(save.IsEnabled);
                var recordConversion=Descendants<Button>(settingsWindow).Single(button=>button.Tag?.ToString()=="0");
                recordConversion.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.False(save.IsEnabled);
                void KeyInput(Key key,bool down)
                {
                    var input=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(settingsWindow),0,key)
                    {RoutedEvent=down?Keyboard.PreviewKeyDownEvent:Keyboard.PreviewKeyUpEvent};
                    settingsWindow.RaiseEvent(input);
                }
                KeyInput(Key.LeftCtrl,true);KeyInput(Key.K,true);
                Assert.Equal("Ctrl+K",((ComboBoxItem)convert.SelectedItem).Content);
                Assert.True(save.IsEnabled);
                Assert.Contains("Recorded Ctrl+K",((TextBlock)settingsWindow.FindName("ShortcutTestText")).Text);
                ((Button)settingsWindow.FindName("TestShortcutButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                KeyInput(Key.LeftCtrl,true);KeyInput(Key.K,true);
                Assert.Contains("Convert formats",((TextBlock)settingsWindow.FindName("ShortcutTestText")).Text);
                recordConversion.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));KeyInput(Key.Escape,true);
                Assert.Equal("Ctrl+K",((ComboBoxItem)convert.SelectedItem).Content);Assert.True(save.IsEnabled);
                recordConversion.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Assert.False(save.IsEnabled);
                tabs.SelectedItem=settingsWindow.FindName("GeneralTab");Assert.True(save.IsEnabled);
                tabs.SelectedItem=settingsWindow.FindName("ShortcutsTab");settingsWindow.UpdateLayout();
                Assert.Equal("Ctrl+K",((ComboBoxItem)convert.SelectedItem).Content);
                settingsWindow.Close();
                var guide=new WelcomeWindow(preferences.Settings);
                try
                {
                    guide.Show();guide.UpdateLayout();
                    Assert.Contains("Ctrl+K",((TextBlock)guide.FindName("ShortcutStep")).Text);
                    Assert.Contains(Descendants<Button>(guide), b => b.Content?.ToString() == "Show me on the wheel");
                    Assert.Contains(Descendants<Button>(guide), b => b.Content?.ToString() == "Try it myself");
                    Assert.InRange(guide.ActualHeight,470,660);
                    string? qa=Environment.GetEnvironmentVariable("FLIQUORA_UI_QA_DIR");
                    if(!string.IsNullOrEmpty(qa))
                    {
                        System.IO.Directory.CreateDirectory(qa);
                        var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap((int)guide.ActualWidth,(int)guide.ActualHeight,96,96,PixelFormats.Pbgra32);bitmap.Render(guide);
                        var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));using var file=System.IO.File.Create(System.IO.Path.Combine(qa,"tutorial-step3.png"));encoder.Save(file);
                    }
                    Assert.False(guide.Completed);Assert.False(guide.ChooseFiles);Assert.Empty(guide.PracticeFiles);
                }
                finally{guide.Close();}
                string cropFile=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"FliquoraCropUI_"+Guid.NewGuid().ToString("N")+".png");
                using(var image=new ImageMagick.MagickImage(ImageMagick.MagickColors.Teal,300,200))image.Write(cropFile);
                var cropWindow=new CropWindow(new[]{cropFile},new WheelTarget("cropImage","CROP","Crop",isTool:true));
                try
                {
                    cropWindow.Show();cropWindow.UpdateLayout();
                    var frame=new System.Windows.Threading.DispatcherFrame();
                    var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(30)};
                    var deadline=DateTime.UtcNow.AddSeconds(5);
                    timer.Tick+=(_,_)=>{if(Descendants<Button>(cropWindow).Any(b=>b.Content?.ToString()=="Save cropped copy"&&b.IsEnabled)||DateTime.UtcNow>=deadline)frame.Continue=false;};
                    timer.Start();System.Windows.Threading.Dispatcher.PushFrame(frame);timer.Stop();
                    Assert.Contains(Descendants<Button>(cropWindow),b=>b.Content?.ToString()=="Save cropped copy"&&b.IsEnabled);
                    Assert.Contains(Descendants<TextBlock>(cropWindow),t=>t.Text.Contains("252 × 168"));
                    Assert.Contains(Descendants<Button>(cropWindow),b=>b.Content?.ToString()=="Draw a new crop");
                    Assert.Equal(.08,cropWindow.Result.CropLeft!.Value,5);
                }
                finally{cropWindow.Close();}
                var pdfResult=new Fliquora.Core.Converters.PdfConverter().ExecuteAsync(new(){SourceFilePath=cropFile,Target=new("pdf","PDF","PDF")},default,null).GetAwaiter().GetResult();
                Assert.True(pdfResult.Success,pdfResult.Message);
                var scanWindow=new ScanOptionsWindow(new[]{pdfResult.OutputPath},new("scanPDF","SCAN PDF","Scan",isTool:true));
                try
                {
                    scanWindow.Show();scanWindow.UpdateLayout();
                    var frame=new System.Windows.Threading.DispatcherFrame();var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(30)};var deadline=DateTime.UtcNow.AddSeconds(6);
                    timer.Tick+=(_,_)=>{if(Descendants<Button>(scanWindow).Any(b=>b.Content?.ToString()=="Create scan PDF"&&b.IsEnabled)||DateTime.UtcNow>=deadline)frame.Continue=false;};
                    timer.Start();System.Windows.Threading.Dispatcher.PushFrame(frame);timer.Stop();
                    Assert.Contains(Descendants<Button>(scanWindow),b=>b.Content?.ToString()=="Create scan PDF"&&b.IsEnabled);
                    Assert.Equal(2,Descendants<Image>(scanWindow).Count(i=>i.Source!=null));
                    Assert.Contains(Descendants<TextBlock>(scanWindow),t=>t.Text.Contains("OCR adds a selectable text layer"));
                    string? qa=Environment.GetEnvironmentVariable("FLIQUORA_UI_QA_DIR");
                    if(qa!=null){var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap((int)scanWindow.ActualWidth,(int)scanWindow.ActualHeight,96,96,PixelFormats.Pbgra32);bitmap.Render(scanWindow);var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));using var file=System.IO.File.Create(System.IO.Path.Combine(qa,"scan-dialog.png"));encoder.Save(file);}
                }
                finally{scanWindow.Close();System.IO.File.Delete(cropFile);System.IO.File.Delete(pdfResult.OutputPath);}
                string workflowsRoot = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "FliquoraWorkflowsUI_" + Guid.NewGuid().ToString("N"));
                var automation = new AutomationStore(workflowsRoot);
                automation.Save(new() { Recipes = new() { new() { Name = "Client images", Steps = new() { new() { Kind = RecipeStepKind.ResizeImage }, new() { Kind = RecipeStepKind.ConvertImage }, new() { Kind = RecipeStepKind.Zip } } } } });
                using (var watchers = new WatchFolderService(new JobQueueService(), workflowsRoot))
                {
                    var workflows = new AutomationWindow(automation, watchers, new JobQueueService());
                    try
                    {
                        workflows.Show(); workflows.UpdateLayout();
                        foreach (string title in new[] { "Saved actions", "Automatic folders", "Customize wheel" })
                        {
                            Descendants<Button>(workflows).Single(b => b.Content?.ToString() == title).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); workflows.UpdateLayout();
                            Assert.Contains(Descendants<Button>(workflows), b => b.Content?.ToString() == "Done");
                            string? qa = Environment.GetEnvironmentVariable("FLIQUORA_UI_QA_DIR");
                            if (qa != null) { var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)workflows.ActualWidth, (int)workflows.ActualHeight, 96, 96, PixelFormats.Pbgra32); bitmap.Render(workflows); var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap)); using var file = System.IO.File.Create(System.IO.Path.Combine(qa, "workflows-" + title.Replace(' ', '-') + ".png")); encoder.Save(file); }
                        }
                        var choices = Descendants<CheckBox>(workflows).Where(c => c.Tag is string).ToArray(); Assert.NotEmpty(choices); choices[0].IsChecked = false;
                        Descendants<Button>(workflows).Single(b => b.Content?.ToString() == "Save wheel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Assert.Contains((string)choices[0].Tag, automation.Settings.Wheels[WheelType.Tools].Hidden);
                    }
                    finally { workflows.Close(); System.IO.Directory.Delete(workflowsRoot, true); }
                }
                WorkflowUiChecks.Run();
                PrintingChecks.Run();
                PrintDeskChecks.Run();
                WheelDismissalChecks.Run();
                completion.TrySetResult();
            }
            catch (Exception ex) { completion.TrySetException(ex); }
            finally { window?.Shutdown(); app?.Shutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        await completion.Task.WaitAsync(TimeSpan.FromSeconds(120));
    }
    private static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) yield return match;
            foreach (var descendant in Descendants<T>(child)) yield return descendant;
        }
    }
}

