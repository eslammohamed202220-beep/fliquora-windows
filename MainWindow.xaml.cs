using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Data;
using VectorIcon = Fliquora.Desktop.UI.Icon;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
using Fliquora.Core.Geometry;
using Fliquora.Core.Models;
using Fliquora.Core.Services;
using Fliquora.Desktop.Interop;
using Fliquora.Desktop.Tray;
using Fliquora.Desktop.Views;
using Fliquora.Desktop.UI;

namespace Fliquora.Desktop;

public partial class MainWindow : Window
{
    private const double WheelCanvasCenter = 180;
    private const double WheelScale = 1.4;
    private const int PageSize = 6;
    private WheelType _currentWheelType;
    private List<WheelTarget> _allTargets = new(), _targets = new();
    private readonly List<System.Windows.Shapes.Path> _petalPaths = new();
    private readonly List<Button> _petalButtons = new();
    private List<string> _currentFilePaths = new();
    private int? _hoveredIndex;
    private int _page, _thumbnailVersion;
    private readonly SettingsService _settingsService;
    private readonly JobQueueService _queueService;
    private readonly AutomationStore _automation;
    private readonly WatchFolderService _folderWorkflows;
    private Win32Hooks? _hooks;
    private OutsideClickDismissal? _outsideDismissal;
    private TrayIconManager? _trayManager;
    private FloatShelfWindow? _shelfWindow;
    private BatchProgressWindow? _progressWindow;
    private ActivityWindow? _activityWindow;
    private WelcomeWindow? _guideWindow;
    private readonly ActivityStore _activity;
    private bool _isExplicitExit, _operationRunning, _settingsOpen, _actionDialogOpen;
    private List<string>? _pendingSelection;
    private bool _activationGuard;
    private Point _activationPoint;
    private readonly bool _preview;
    private readonly DispatcherTimer _pageTimer = new() { Interval = TimeSpan.FromMilliseconds(550) };
    private int _pageDirection;
    private bool _pageArmed = true;

    public MainWindow() : this(null, false) { }
    internal MainWindow(string? stateDirectory, bool preview)
    {
        _preview = preview || Environment.GetCommandLineArgs().Contains("--preview");
        _settingsService = new SettingsService(stateDirectory); _automation = new AutomationStore(stateDirectory);
        ThemeService.Apply(_settingsService.Settings.Theme);
        _queueService = new JobQueueService(preferences: () => _settingsService.Settings);
        _folderWorkflows = new WatchFolderService(_queueService, stateDirectory);
        _automation.Changed += () => { if (!_preview) _folderWorkflows.Configure(_automation.Settings); BuildWheel(_currentFilePaths); };
        _activity = new ActivityStore(stateDirectory, persist: _settingsService.Settings.RememberActivity);
        _queueService.BatchStarted += _activity.RecordMany;
        _queueService.JobStarted += _activity.Record;
        _queueService.JobFinished += _activity.Record;
        InitializeComponent();
        Style = (Style)FindResource(typeof(Window));
        if (_preview) ShowInTaskbar = true;
        Closing += MainWindow_Closing;
        IsVisibleChanged += (_, _) => { if (IsVisible && SystemParameters.ClientAreaAnimation) RootLayout.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120))); };
        Deactivated += (_, _) => { if (IsLoaded && IsVisible && CanDismissWheel() && !_preview) DismissWheel(); };
        _pageTimer.Tick += (_, _) => { _pageTimer.Stop(); if (_pageDirection != 0 && _pageArmed) { _pageArmed=false; ChangePage(_pageDirection); } };
        SoundService.SoundEnabled = _settingsService.Settings.SoundFeedback;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _outsideDismissal = new OutsideClickDismissal(this, ContainsWheelScreenPoint, CanDismissWheel, DismissWheel);
        _shelfWindow = new FloatShelfWindow();
        _progressWindow = new BatchProgressWindow(_queueService, () => _settingsService.Settings);
        _progressWindow.ActivityRequested += OpenActivity;
        _activityWindow = new ActivityWindow(_queueService, _activity, () => _settingsService.Settings);
        if (!_preview)
        {
        _trayManager = new TrayIconManager(_settingsService);
        _trayManager.ShowWheelRequested += () => Dispatcher.Invoke(() => OpenFiles(Array.Empty<string>()));
        _trayManager.ToggleFloatShelfRequested += () => Dispatcher.Invoke(ToggleShelf);
        _trayManager.OpenSettingsRequested += () => Dispatcher.Invoke(OpenSettings);
        _trayManager.OpenActivityRequested += () => Dispatcher.Invoke(OpenActivity);
        _trayManager.OpenGuideRequested += () => Dispatcher.Invoke(OpenGuide);
        _trayManager.OpenWorkflowsRequested += () => Dispatcher.Invoke(OpenWorkflows);
        _trayManager.ExitRequested += () => { _isExplicitExit = true; Application.Current.Shutdown(); };
        }
        ConfigureHooks();
        if (!_preview) _folderWorkflows.Configure(_automation.Settings);
        if (!_preview && _settingsService.Settings.ContextMenuEnabled) ContextMenuHelper.InstallContextMenu();
        var args = Environment.GetCommandLineArgs().Skip(1).ToArray();
        BuildWheel(args.Where(File.Exists));
        if (args.Contains("--background")) Dispatcher.BeginInvoke(new Action(Hide), DispatcherPriority.Loaded);
        if (_settingsService.Settings.ShowFloatShelfOnStartup) _shelfWindow.Show();
        if (args.Contains("--activity")) Dispatcher.BeginInvoke(new Action(OpenActivity), DispatcherPriority.Loaded);
        if (args.Contains("--preferences")) Dispatcher.BeginInvoke(new Action(OpenSettings), DispatcherPriority.Loaded);
        if (args.Contains("--print")) Dispatcher.BeginInvoke(new Action(() => ShowPrint(args.Where(File.Exists))), DispatcherPriority.Loaded);
        if (args.Contains("--tour")) Dispatcher.BeginInvoke(new Action(async () => await StartPracticeAsync(true)), DispatcherPriority.Loaded);
        else if (args.Contains("--guide") || (!_preview && !args.Contains("--activity") && !args.Contains("--print") && !_settingsService.Settings.HasSeenWelcome && !args.Any(File.Exists)))
            Dispatcher.BeginInvoke(new Action(OpenGuide), DispatcherPriority.Loaded);
    }

    private void ConfigureHooks()
    {
        _hooks?.Dispose(); _hooks = null;
        if (!_settingsService.Settings.GlobalHookEnabled || _preview) return;
        try
        {
            _hooks = new Win32Hooks(_settingsService.Settings);
            _hooks.WheelTriggered += OnGlobalWheelTriggered;
            _hooks.WheelDismissed += () => Dispatcher.BeginInvoke(new Action(() => { if (CanDismissWheel()) DismissWheel(); }));
            _hooks.Start();
        }
        catch (Exception ex) { App.LogCrash("Input", ex); }
    }

    private bool CanDismissWheel() => !_settingsOpen && !_actionDialogOpen && _practiceCoach == null;

    private bool ContainsWheelScreenPoint(Point screenPoint)
    {
        foreach (var panel in new[] { WheelHeader, WheelTabs, WheelFooter })
        {
            var point = panel.PointFromScreen(screenPoint);
            if (new RectangleGeometry(new Rect(0, 0, panel.ActualWidth, panel.ActualHeight),
                panel.CornerRadius.TopLeft, panel.CornerRadius.TopLeft).FillContains(point)) return true;
        }
        var wheelPoint = WheelSurface.PointFromScreen(screenPoint);
        return new EllipseGeometry(new Rect(0, 0, WheelSurface.ActualWidth, WheelSurface.ActualHeight)).FillContains(wheelPoint);
    }

    private void DismissWheel()
    {
        if (_practiceCoach != null) { EndPractice(); return; }
        _pageTimer.Stop(); _pageDirection = 0; _pageArmed = true; _activationGuard = false;
        Hide();
        if (!_operationRunning) SetHover(null, false);
    }

    public void OpenFiles(IEnumerable<string> files)
    {
        var selection = files.Where(p => File.Exists(p) || Directory.Exists(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (_operationRunning && selection.Count > 0) { _pendingSelection = selection; return; }
        if (selection.Count > 0) { _currentWheelType = WheelType.Conversions; _page=0; BuildWheel(selection); }
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        if (!IsVisible) Show();
        Activate();
    }

    public void BuildWheel(IEnumerable<string>? filePaths = null)
    {
        var files = filePaths?.ToList() ?? new();
        bool changed = !files.SequenceEqual(_currentFilePaths, StringComparer.OrdinalIgnoreCase);
        _currentFilePaths = files;
        if (changed) { _page = 0; _ = UpdateThumbnailAsync(); }
        var availableTargets = FliquoraCatalog.GetTargets(_currentFilePaths, _currentWheelType);
        _allTargets = _practiceCoach != null ? availableTargets.ToList() : RecipeCapabilities.Customize(availableTargets, _currentWheelType, _automation.Settings, _currentFilePaths);
        int pages = Math.Max(1, (int)Math.Ceiling(_allTargets.Count / (double)PageSize));
        _page = Math.Clamp(_page, 0, pages-1);
        _targets = _allTargets.Skip(_page * PageSize).Take(PageSize).ToList();
        _hoveredIndex=null; PetalCanvas.Children.Clear(); _petalPaths.Clear(); _petalButtons.Clear();
        for (int i=0;i<_targets.Count;i++)
        {
            var target = _targets[i];
            var shape = Geometry.Parse(FliquoraMath.GetPetalSvgPath(i, _targets.Count));
            var group = new TransformGroup(); group.Children.Add(new ScaleTransform(WheelScale,WheelScale)); group.Children.Add(new TranslateTransform(WheelCanvasCenter,WheelCanvasCenter));
            var path = new System.Windows.Shapes.Path { Data=shape, RenderTransform=group, StrokeThickness=0.75, IsHitTestVisible=false };
            path.SetResourceReference(System.Windows.Shapes.Shape.FillProperty,"PanelBrush"); path.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,"BorderBrush");
            PetalCanvas.Children.Add(path); _petalPaths.Add(path);
            var stack = new StackPanel { VerticalAlignment=VerticalAlignment.Center };
            var icon = new VectorIcon { Kind=IconKind(target), Width=22, Height=22, HorizontalAlignment=HorizontalAlignment.Center, Margin=new Thickness(0,0,0,7) };
            icon.SetBinding(VectorIcon.StrokeProperty, new System.Windows.Data.Binding("Foreground") { RelativeSource=new RelativeSource(RelativeSourceMode.FindAncestor,typeof(Button),1) });
            stack.Children.Add(icon);
            var label = new TextBlock { Text=Label(target), FontSize=12.5, FontWeight=FontWeights.SemiBold, TextAlignment=TextAlignment.Center, TextWrapping=TextWrapping.Wrap, MaxWidth=88 };
            label.SetBinding(TextBlock.ForegroundProperty,new System.Windows.Data.Binding("Foreground") { RelativeSource=new RelativeSource(RelativeSourceMode.FindAncestor,typeof(Button),1) });
            stack.Children.Add(label);
            var button = new Button { Content=stack, Width=94, Height=70, Background=Brushes.Transparent, BorderThickness=new Thickness(0), Padding=new Thickness(0), ToolTip=target.Description };
            button.SetResourceReference(Control.ForegroundProperty,"TextBrush");
            System.Windows.Automation.AutomationProperties.SetName(button,target.Name);
            button.Click += async (_, ev) => { ev.Handled=true; await ExecuteTargetAsync(target,_currentFilePaths); };
            int index=i; button.GotKeyboardFocus += (_,_) => SetHover(index,false);
            var point = FliquoraMath.GetLabelCenter(i,_targets.Count);
            Canvas.SetLeft(button,WheelCanvasCenter + point.X * WheelScale -47); Canvas.SetTop(button,WheelCanvasCenter+point.Y * WheelScale-35);
            PetalCanvas.Children.Add(button); _petalButtons.Add(button);
        }
        PageControls.Visibility = pages>1 ? Visibility.Visible : Visibility.Collapsed;
        PageLabel.Text=$"{_page+1}/{pages}";
        UpdateModeButtons(); ResetCenterPrompt();
    }

    private static string Label(WheelTarget target) => target.Id switch
    {
        "resize50"=>"Resize", "cropImage"=>"Crop", "editImage"=>"Grayscale", "createPDF"=>"Create PDF", "metadata"=>"Clean metadata",
        "rotateImage" or "rotatePDF"=>"Rotate 90°", "flipImage"=>"Flip", "compress"=>"Compress", "pagesPDF"=>"Choose pages",
        "mergePDF"=>"Merge PDFs", "splitPDF"=>"Split pages", "reversePDF"=>"Reverse pages", "copyPath"=>"Copy paths", "explorer"=>"Show in folder",
        "terminal"=>"Terminal", "float"=>"File shelf", "copy"=>"Copy files", "extract"=>"Extract ZIP", "savedActions"=>"Saved actions", _=>target.Title
    };
    private static string IconKind(WheelTarget target) => target.Id switch
    {
        "pdf" or "createPDF" => "pdf", "zip" => "zip",
        "jpg" or "png" or "webp" or "avif" or "bmp" or "tiff" or "ico" => "image",
        "mp4" or "mov" or "mkv" or "webm" or "avi" or "gif" => "video",
        "mp3" or "wav" or "flac" or "m4a" or "aac" or "ogg" or "opus" => "audio",
        "txt" or "md" => "text", "savedActions" => "workflow", _ => target.Recipe != null ? "workflow" : target.Id
    };
    private void UpdateModeButtons()
    {
        BtnConvert.ToolTip = ShortcutTip(_settingsService.Settings.ModifierKeyConversion, "Convert formats");
        BtnTools.ToolTip = ShortcutTip(_settingsService.Settings.ModifierKeyTools, "Editing tools");
        BtnActions.ToolTip = ShortcutTip(_settingsService.Settings.ModifierKeyActions, "File actions");
        BtnPrint.ToolTip = "Print PDFs, photos and Office files · choose a printer and review before sending";
        foreach (var (button,mode) in new[] { (BtnConvert,WheelType.Conversions),(BtnTools,WheelType.Tools),(BtnActions,WheelType.Actions),(BtnPrint,WheelType.Print) })
        {
            bool selected=_currentWheelType==mode;
            button.SetResourceReference(Control.BackgroundProperty,selected?"AccentSoftBrush":"SurfaceBrush");
            button.SetResourceReference(Control.ForegroundProperty,selected?"AccentBrush":"MutedBrush");
        }
    }
    private static string ShortcutTip(string shortcut, string action) => shortcut == DragShortcuts.Disabled
        ? action + " · Drag shortcut disabled" : shortcut + " while dragging · " + action;
    private async Task UpdateThumbnailAsync()
    {
        int version=++_thumbnailVersion;
        FilePreview.Source=null;
        if (_currentFilePaths.Count==0) return;
        var thumbnail = await ThumbnailService.LoadAsync(_currentFilePaths[0]);
        if (version!=_thumbnailVersion) return;
        FilePreview.Source=thumbnail;
        if (!_hoveredIndex.HasValue) ResetCenterPrompt();
    }
    private void ResetCenterPrompt()
    {
        SelectionCount.Text=_currentFilePaths.Count>0?$"{_currentFilePaths.Count} selected":"";
        CenterGlyph.Kind=_currentFilePaths.Count==0?"plus":_currentFilePaths.Count>1?"pagesPDF":"file";
        PreviewFrame.Visibility=FilePreview.Source==null?Visibility.Collapsed:Visibility.Visible;
        CenterGlyph.Visibility=FilePreview.Source==null?Visibility.Visible:Visibility.Collapsed;
        CenterTitle.Text=_currentFilePaths.Count==0?"Drop files":_currentFilePaths.Count>1?$"{_currentFilePaths.Count} files":Path.GetFileName(_currentFilePaths[0]);
        CenterSub.Text=_currentFilePaths.Count==0?"or choose with +":_currentFilePaths.Count>1?"One selection":Path.GetExtension(_currentFilePaths[0]).TrimStart('.').ToUpperInvariant();
        ContextTitle.Text=_targets.Count==0?"No actions for this selection":_currentFilePaths.Count==0?"A little less file work.":_currentWheelType==WheelType.Print?"Choose your print setup":_currentWheelType==WheelType.Conversions?"Choose your format":_currentWheelType==WheelType.Tools?"Make it just right":"Keep things moving";
        if (_currentWheelType == WheelType.Print) { BottomStatus.Text = _targets.Count == 0 ? "Print accepts PDFs, photos, DOCX, PPTX and XLSX. Office preparation requires Microsoft Office." : "Choose a printer and review before sending · originals kept"; return; }
        BottomStatus.Text=_targets.Count==0?"Try Actions for file operations · Esc to dismiss":_currentFilePaths.Count==0?"Drop files or use + · click outside to dismiss":"Originals kept · click outside or Esc to dismiss";
        if(_currentWheelType!=WheelType.Actions&&_currentFilePaths.Any(p=>Fliquora.Core.Converters.MediaConverter.IsVideo(p)||Fliquora.Core.Converters.MediaConverter.IsAudio(p))&&!Fliquora.Core.Converters.MediaConverter.Available)
        {ContextTitle.Text="Audio/video tools need repair";BottomStatus.Text="Reinstall the complete Fliquora package to restore FFmpeg and FFprobe. File actions are still available.";}
    }
    private void ApplyHoverVisuals()
    {
        for(int i=0;i<_petalPaths.Count;i++)
        {
            bool active=_hoveredIndex==i;
            _petalPaths[i].SetResourceReference(System.Windows.Shapes.Shape.FillProperty,active?"AccentSoftBrush":"PanelBrush");
            _petalPaths[i].SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,active?"AccentBrush":"BorderBrush");
            _petalPaths[i].StrokeThickness=active?1.3:0.75;
            _petalButtons[i].SetResourceReference(Control.ForegroundProperty,active?"AccentBrush":"TextBrush");
        }
    }
    private void SetHover(int? index,bool dragging)
    {
        if(_hoveredIndex==index) return;
        _hoveredIndex=index; ApplyHoverVisuals();
        if(index is int i && i<_targets.Count)
        {
            var target=_targets[i];
            CenterGlyph.Kind=IconKind(target); CenterGlyph.Visibility=Visibility.Visible; PreviewFrame.Visibility=Visibility.Collapsed;
            CenterTitle.Text=Label(target); CenterSub.Text=dragging?"Release to apply":"Click or Enter";
            ContextTitle.Text=target.Name;
            BottomStatus.Text=target.Description;
            SoundService.PlayTick();
        }
        else ResetCenterPrompt();
    }
    private int? Hit(Point point)=>FliquoraMath.HitTest((point.X-WheelCanvasCenter)/WheelScale,(point.Y-WheelCanvasCenter)/WheelScale,_targets.Count);
    private bool PointerHasMoved()
    {
        if (!_activationGuard) return true;
        Win32Hooks.GetCursorPos(out var point);
        if ((new Point(point.X, point.Y) - _activationPoint).Length < 10) return false;
        _activationGuard = false; return true;
    }
    private void Window_MouseMove(object sender,MouseEventArgs e) { if(!_operationRunning && !_practiceDemo && PointerHasMoved()) SetHover(Hit(e.GetPosition(PetalCanvas)),false); }
    private void Window_MouseLeave(object sender,MouseEventArgs e) { if(!_operationRunning && !_practiceDemo) SetHover(null,false); }
    private void Window_PreviewDragOver(object sender,DragEventArgs e)
    {
        e.Handled=true; e.Effects=DragDropEffects.None;
        if(_operationRunning || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if(e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
        if (_practiceCoach != null && files.Any(f => !f.Equals(_practiceSource, StringComparison.OrdinalIgnoreCase))) return;
        if (_practiceCoach == null && IsOverPrintTab(e))
        {
            _currentWheelType = WheelType.Print; _page = 0; BuildWheel(files); e.Effects = e.AllowedEffects & DragDropEffects.Copy; return;
        }
        if(!files.SequenceEqual(_currentFilePaths,StringComparer.OrdinalIgnoreCase)) BuildWheel(files);
        e.Effects=e.AllowedEffects & DragDropEffects.Copy;
        var p=e.GetPosition(PageControls);
        bool inPager=PageControls.IsVisible && p.Y>=0 && p.Y<=PageControls.ActualHeight && p.X>=0 && p.X<=PageControls.ActualWidth;
        if(inPager) ArmPage(p.X<PageControls.ActualWidth/2?-1:1);
        else { _pageTimer.Stop(); _pageDirection=0; _pageArmed=true; }
        SetHover(PointerHasMoved() ? Hit(e.GetPosition(PetalCanvas)) : null,true);
    }
    private void Window_PreviewDragLeave(object sender,DragEventArgs e) { _pageTimer.Stop(); if(!_operationRunning) SetHover(null,false); }
    private async void Window_Drop(object sender,DragEventArgs e)
    {
        e.Handled=true; _pageTimer.Stop();
        if(_operationRunning || e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
        if (_practiceCoach != null && files.Any(f => !f.Equals(_practiceSource, StringComparison.OrdinalIgnoreCase))) return;
        if (_practiceCoach == null && IsOverPrintTab(e)) { await ExecuteTargetAsync(new("print", "PRINT", "Print PDFs, photos and Office files", isAction: true), files); return; }
        int? index=PointerHasMoved() ? Hit(e.GetPosition(PetalCanvas)) : null;
        if(index is int i) await ExecuteTargetAsync(_targets[i],files);
        else { BuildWheel(files); }
    }
    private bool IsOverPrintTab(DragEventArgs e)
    { var point = e.GetPosition(BtnPrint); return point.X >= 0 && point.Y >= 0 && point.X < BtnPrint.ActualWidth && point.Y < BtnPrint.ActualHeight; }
    private async void Window_MouseLeftButtonDown(object sender,MouseButtonEventArgs e)
    {
        int? index=Hit(e.GetPosition(PetalCanvas));
        if(index is int i) { e.Handled=true; await ExecuteTargetAsync(_targets[i],_currentFilePaths); }
    }
    private void Header_DragMove(object sender,MouseButtonEventArgs e) { if(e.LeftButton==MouseButtonState.Pressed) DragMove(); }
    private void Mode_Click(object sender,RoutedEventArgs e) { if(sender is Button b && Enum.TryParse<WheelType>(b.Tag?.ToString(),out var mode)) { _currentWheelType=mode; _page=0; BuildWheel(_currentFilePaths); } }
    private void ChangePage(int direction) { int pages=Math.Max(1,(int)Math.Ceiling(_allTargets.Count/(double)PageSize)); _page=(_page+direction+pages)%pages; BuildWheel(_currentFilePaths); }
    private void PreviousPage_Click(object s,RoutedEventArgs e)=>ChangePage(-1);
    private void NextPage_Click(object s,RoutedEventArgs e)=>ChangePage(1);
    private void ArmPage(int direction) { if(_pageDirection==direction || !_pageArmed) return; _pageDirection=direction; _pageTimer.Start(); }
    private void PreviousPage_DragOver(object s,DragEventArgs e)=>ArmPage(-1);
    private void NextPage_DragOver(object s,DragEventArgs e)=>ArmPage(1);
    private void Page_DragLeave(object s,DragEventArgs e) { _pageDirection=0; _pageTimer.Stop(); _pageArmed=true; }
    private async void Window_PreviewKeyDown(object sender,KeyEventArgs e)
    {
        if (e.Key == Key.O && Keyboard.Modifiers == ModifierKeys.Control) { PickFiles_Click(this, new RoutedEventArgs()); e.Handled = true; return; }
        if (e.Key == Key.J && Keyboard.Modifiers == ModifierKeys.Control) { OpenActivity(); e.Handled = true; return; }
        if(e.Key==Key.Escape) { DismissWheel(); e.Handled=true; return; }
        if(e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            _activationGuard = false;
            if(_targets.Count==0) return;
            int step=e.Key is Key.Left or Key.Up?-1:1;
            SetHover(((_hoveredIndex??(step>0?-1:0))+step+_targets.Count)%_targets.Count,false);
            if (_hoveredIndex is int focus) _petalButtons[focus].Focus();
            e.Handled=true;
        }
        else if(e.Key==Key.Enter && _hoveredIndex is int i) { e.Handled=true; await ExecuteTargetAsync(_targets[i],_currentFilePaths); }
        else if(e.Key==Key.PageDown) { ChangePage(1); e.Handled=true; }
        else if(e.Key==Key.PageUp) { ChangePage(-1); e.Handled=true; }
    }
    private void PickFiles_Click(object sender,RoutedEventArgs e)
    {
        if (_practiceCoach != null) EndPractice();
        _settingsOpen=true;
        try { var dialog=new OpenFileDialog { Multiselect=true, Title="Choose files for Fliquora" }; if(dialog.ShowDialog(this)==true) { _page=0; BuildWheel(dialog.FileNames); } }
        finally { _settingsOpen=false; }
    }
    private void OpenSettings()
    {
        _settingsOpen=true;
        try
        {
            var settings=new SettingsWindow(_settingsService);
            if(IsVisible) settings.Owner=this;
            settings.ShowDialog();
            ThemeService.Apply(_settingsService.Settings.Theme); ConfigureHooks(); BuildWheel(_currentFilePaths);
            _activity.SetPersistence(_settingsService.Settings.RememberActivity);
        }
        finally { _settingsOpen=false; }
    }
    private void Settings_Click(object sender,RoutedEventArgs e)=>OpenSettings();
    private void Workflows_Click(object sender,RoutedEventArgs e)=>OpenWorkflows();
    private void OpenWorkflows()
    {
        if (_settingsOpen || _actionDialogOpen) return;
        _settingsOpen = true;
        try { var window = new AutomationWindow(_automation, _folderWorkflows, _queueService); if (IsVisible) window.Owner = this; window.ShowDialog(); BuildWheel(_currentFilePaths); }
        finally { _settingsOpen = false; }
    }
    private void Activity_Click(object sender,RoutedEventArgs e)=>OpenActivity();
    public void ShowActivity() => OpenActivity();
    public async void ShowPrint(IEnumerable<string> files)
    { if (_settingsOpen || _actionDialogOpen || _operationRunning) return; _currentWheelType = WheelType.Print; BuildWheel(files); await ExecuteTargetAsync(new("print", "PRINT", "Print PDFs, photos and Office files", isAction: true), files); }
    public string? GetUpdateBlockReason() => UpdateReadiness.GetBlockReason(
        _operationRunning || _queueService.State.GetAllJobs().Any(j => j.Status is JobStatus.Pending or JobStatus.Processing) ||
            _folderWorkflows.Status.Any(s => s.Running),
        _settingsOpen && _guideWindow?.IsVisible != true,
        _actionDialogOpen);
    public void ShutdownIfIdle()
    {
        if (GetUpdateBlockReason() != null) return;
        _isExplicitExit = true;
        _guideWindow?.Close();
        Application.Current.Shutdown();
    }
    private void OpenActivity()
    {
        if (_activityWindow == null) return;
        Hide();
        if (_activityWindow.WindowState == WindowState.Minimized) _activityWindow.WindowState = WindowState.Normal;
        _activityWindow.Show(); _activityWindow.Activate();
    }
    public void OpenGuide()
    {
        if(_settingsOpen||_actionDialogOpen)return;
        _settingsOpen = true;
        try
        {
            var guide = new WelcomeWindow(_settingsService.Settings);
            _guideWindow = guide;
            if (IsVisible) guide.Owner = this;
            guide.ShowDialog();
            if (_isExplicitExit) return;
            if (!_preview && guide.Completed) { _settingsService.Settings.HasSeenWelcome = true; _settingsService.Save(updateStartup: false); }
            if (guide.StartTourRequested) { Dispatcher.BeginInvoke(new Action(async () => await StartPracticeAsync(guide.AutoPlay))); return; }
            if(guide.PracticeFiles.Count>0)OpenFiles(guide.PracticeFiles);
            else if (guide.ChooseFiles) { OpenFiles(Array.Empty<string>()); PickFiles_Click(this, new RoutedEventArgs()); }
        }
        finally { _guideWindow = null; _settingsOpen = false; }
    }
    private void ToggleShelf() { if(_shelfWindow==null)return; if(_shelfWindow.IsVisible)_shelfWindow.Hide();else{_shelfWindow.Show();_shelfWindow.Activate();} }
    private void Shelf_Click(object sender,RoutedEventArgs e)=>ToggleShelf();
    private void Close_Click(object sender,RoutedEventArgs e)=>DismissWheel();
    private void OnGlobalWheelTriggered(WheelType mode,Point ignored)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if(_operationRunning || _settingsOpen)return;
            if (_practiceCoach != null) { if (_practiceCoach.IsDragging) ShowPracticeWheel(); return; }
            var selected=ShellExplorerHelper.GetSelectedExplorerFiles();
            _currentFilePaths=selected;
            _currentWheelType=mode; _page=0; BuildWheel(_currentFilePaths); _=UpdateThumbnailAsync();
            if(!IsVisible)Show();
            ScreenPlacement.NearCursor(this,232,296);
            Win32Hooks.GetCursorPos(out var cursor);
            _activationPoint = new Point(cursor.X, cursor.Y); _activationGuard = true;
        }));
    }
    private void MainWindow_Closing(object? sender,System.ComponentModel.CancelEventArgs e)
    {
        if(!_isExplicitExit) {e.Cancel=true;Hide();return;}
        if (_practiceCoach != null) EndPractice();
        _pageTimer.Stop();_folderWorkflows.Dispose();_queueService.CancelAll();_outsideDismissal?.Dispose();_hooks?.Dispose();_trayManager?.Dispose();_shelfWindow?.Close();_progressWindow?.Close();_activityWindow?.Shutdown();
    }

    private async Task ExecuteTargetAsync(WheelTarget selectedTarget, IEnumerable<string> filesList)
    {
        if (_practiceCoach != null)
        {
            if (_practiceDemo || _operationRunning) return;
            if (selectedTarget.Id == "webp" && filesList.All(f => f.Equals(_practiceSource, StringComparison.OrdinalIgnoreCase))) await ConvertPracticeAsync();
            else _practiceCoach.WheelReady();
            return;
        }
        if (selectedTarget.Id == "savedActions") { OpenWorkflows(); return; }
        if (_operationRunning) return;
        _operationRunning = true;
        _actionDialogOpen = true;
        try
        {
        var files = filesList.ToList();
        if (files.Count == 0)
        {
            var picker = new OpenFileDialog { Multiselect = true, Title = "Choose files to " + selectedTarget.Name.ToLowerInvariant() };
            if (selectedTarget.Id.StartsWith("print", StringComparison.Ordinal)) picker.Filter = "Print files|*.pdf;*.docx;*.pptx;*.xlsx;*.jpg;*.jpeg;*.png;*.webp;*.heic;*.avif;*.bmp;*.tif;*.tiff;*.gif;*.ico";
            if (picker.ShowDialog(this) != true) return;
            files = picker.FileNames.ToList();
            BuildWheel(files);
        }

        if (selectedTarget.Recipe is { } recipe && !RecipeCapabilities.Supports(recipe, files))
            throw new NotSupportedException("This selection is not compatible with every recipe step. Open Workflows to review the recipe.");
        if (selectedTarget.Id is "print" or "printBW" or "printTwo" or "printFour")
        {
            var printing = new PrintDeskWindow(files, selectedTarget.Id) { Owner = this };
            printing.ShowDialog(); BottomStatus.Text = printing.ResultMessage ?? "Print closed. No automatic reprint."; return;
        }
        if (selectedTarget.Id == "targetSize")
        {
            var compression = new TargetSizeWindow(files, selectedTarget) { Owner = this };
            if (compression.ShowDialog() != true) return; selectedTarget = compression.Result;
        }
        if(selectedTarget.Id=="cropImage" && files.All(FliquoraCatalog.IsSupportedImage))
        {
            var crop=new CropWindow(files,selectedTarget){Owner=this};
            if(crop.ShowDialog()!=true)return;selectedTarget=crop.Result;
        }
        if(selectedTarget.Id=="cropPDF")
        {
            var crop=new CropWindow(files,selectedTarget){Owner=this};
            if(crop.ShowDialog()!=true)return;selectedTarget=crop.Result;
        }
        if(selectedTarget.Id=="scanPDF")
        {
            var scan=new ScanOptionsWindow(files,selectedTarget){Owner=this};
            if(scan.ShowDialog()!=true)return;selectedTarget=scan.Result;
        }
        if(selectedTarget.Id is "compressVideo" or "resizeVideo" or "trimVideo" or "videoSnapshots" or "changeVideoSpeed" or "trimAudio" or "compressAudio" or "changeAudioSpeed" or "fadeAudio")
        {
            var media=new MediaOptionsWindow(files,selectedTarget){Owner=this};
            if(media.ShowDialog()!=true)return;selectedTarget=media.Result;
        }
        if (selectedTarget.Id is "resize50" or "compress" && files.All(FliquoraCatalog.IsSupportedImage))
        {
            var editor = new ImageAdjustWindow(files, selectedTarget) { Owner = this };
            if (editor.ShowDialog() != true) return;
            selectedTarget = editor.Result;
        }

        if (selectedTarget.Id == "pagesPDF")
        {
            if (files.Count != 1)
            {
                BottomStatus.Text = "Choose one PDF to extract or reorder pages.";
                return;
            }
            int count = await Task.Run(() =>
            {
                using var pdf = PdfSharp.Pdf.IO.PdfReader.Open(files[0], PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
                return pdf.PageCount;
            });
            var dialog = new PdfPagesWindow(count, files[0]) { Owner = this };
            if (dialog.ShowDialog() != true) return;
            selectedTarget = new WheelTarget(selectedTarget.Id, selectedTarget.Title, selectedTarget.Name, isTool: true) { PageSelection = dialog.Selection };
        }
        if (selectedTarget.Id == "compress" && files.All(Fliquora.Core.Converters.PdfConverter.IsPdf) &&
            MessageBox.Show(this, "Create a compact image PDF at 120 DPI? Text becomes part of the page image. Originals are preserved.",
                "Compress PDF", MessageBoxButton.OKCancel, MessageBoxImage.Information) != MessageBoxResult.OK) return;

        _actionDialogOpen = false;
        if (selectedTarget.IsAction)
        {
            if (selectedTarget.Id == "copyPath") Clipboard.SetText(string.Join(Environment.NewLine, files));
            if (selectedTarget.Id == "copy")
            {
                var paths = new System.Collections.Specialized.StringCollection();
                paths.AddRange(files.ToArray());
                Clipboard.SetFileDropList(paths);
            }
            foreach (var f in files)
            {
                if (selectedTarget.Id == "float") _shelfWindow?.AddFile(f);
                else if (selectedTarget.Id == "terminal")
                {
                    string dir = Directory.Exists(f) ? f : (System.IO.Path.GetDirectoryName(f) ?? ".");
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("powershell.exe", "-NoExit") { UseShellExecute = true, WorkingDirectory = dir });
                }
                else if (selectedTarget.Id == "explorer")
                {
                    System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{f}\"");
                }
            }

            CenterTitle.Text = "Ready";
            CenterSub.Text = selectedTarget.Title;
            BottomStatus.Text = $"{selectedTarget.Name} applied.";
        }
        else
        {
            CenterTitle.Text = "Working…";
            CenterSub.Text = selectedTarget.Title;
            BottomStatus.Text = $"Processing {files.Count} file(s) with {selectedTarget.Name}…";

            var jobs = await _queueService.EnqueueBatchAsync(files, selectedTarget);

            int succeeded = jobs.Count(j => j.Status == JobStatus.Completed);
            int failed = jobs.Count(j => j.Status == JobStatus.Failed);
            int cancelled = jobs.Count(j => j.Status == JobStatus.Cancelled);
            CenterTitle.Text = failed > 0 ? "Needs attention" : cancelled > 0 ? "Cancelled" : "Ready";
            CenterSub.Text = selectedTarget.Title;
            BottomStatus.Text = $"{succeeded} completed, {failed} failed, {cancelled} cancelled.";
            if (failed > 0 || cancelled > 0) return;
        }

        SoundService.PlaySuccess();
        await Task.Delay(1000);
        if (!_preview) Hide();
        ResetCenterPrompt();
        ApplyHoverVisuals();
        }
        catch (Exception ex)
        {
            CenterTitle.Text = "Needs attention";
            BottomStatus.Text = ex.Message;
        }
        finally
        {
            _actionDialogOpen = false;
            _operationRunning = false;
            if (_pendingSelection is { } pending) { _pendingSelection = null; OpenFiles(pending); }
        }
    }


}

