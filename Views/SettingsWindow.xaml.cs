using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using Fliquora.Core.Models;
using Fliquora.Core.Services;
using Fliquora.Desktop.Interop;
using Fliquora.Desktop.UI;

namespace Fliquora.Desktop.Views;
public partial class SettingsWindow : Window
{
    private readonly SettingsService _settingsService;
    private ComboBox[] ShortcutBoxes => new[] { ModConvertCombo, ModToolsCombo, ModActionsCombo };
    private readonly HashSet<int> _recordKeys = new();
    private int? _recording;
    private bool _ready;
    public SettingsWindow(SettingsService settings)
    {
        InitializeComponent(); _settingsService=settings;
        WindowFinish.Attach(this);
        SourceInitialized += (_, _) => ScreenPlacement.FitAndCenter(this);
        var s=settings.Settings;
        StartWithWinCheck.IsChecked=s.StartWithWindows; SoundCheck.IsChecked=s.SoundFeedback;
        HooksCheck.IsChecked=s.GlobalHookEnabled; ContextMenuCheck.IsChecked=s.ContextMenuEnabled;
        Select(ThemeCombo,s.Theme);
        foreach (var box in ShortcutBoxes) foreach (string choice in DragShortcuts.Choices) box.Items.Add(new ComboBoxItem { Content=choice });
        RestoreSavedShortcuts();
        RadioSameDir.IsChecked=s.OutputMode==OutputFolderMode.SameAsSource; RadioCustomDir.IsChecked=s.OutputMode==OutputFolderMode.CustomDirectory;
        OutputFolderText.Text=s.CustomOutputDirectory;
        RememberCheck.IsChecked=s.RememberActivity; ProgressCheck.IsChecked=s.ShowProgressPanel;
        Select(ParallelCombo,Math.Clamp(s.MaxConcurrentJobs,1,8).ToString());
        _ready=true; UpdateShortcutFeedback();
        Deactivated += (_, _) => CancelRecording();
    }
    private void SettingsTabs_SelectionChanged(object sender,SelectionChangedEventArgs e)
    {
        if(e.Source==SettingsTabs)CancelRecording();
    }
    private static void Select(ComboBox combo,string text) { combo.SelectedItem=combo.Items.Cast<ComboBoxItem>().FirstOrDefault(i=>i.Content?.ToString()==text)??combo.Items[0]; }
    private static string Value(ComboBox combo)=>((ComboBoxItem)combo.SelectedItem).Content.ToString()!;
    private void SetShortcut(ComboBox box,string value)
    {
        string normalized=DragShortcuts.Normalize(value) ?? value;
        if (!box.Items.Cast<ComboBoxItem>().Any(i=>i.Content?.ToString()==normalized)) box.Items.Add(new ComboBoxItem { Content=normalized });
        Select(box,normalized);
    }
    private void RestoreSavedShortcuts()
    {
        var s=_settingsService.Settings;
        SetShortcut(ModConvertCombo,s.ModifierKeyConversion); SetShortcut(ModToolsCombo,s.ModifierKeyTools); SetShortcut(ModActionsCombo,s.ModifierKeyActions);
    }
    private void Recommended_Click(object sender,RoutedEventArgs e) => ApplyPreset("F6","F7","F8");
    private void Classic_Click(object sender,RoutedEventArgs e) => ApplyPreset("Shift","Alt","Ctrl");
    private void ApplyPreset(string convert,string tools,string actions)
    { CancelRecording(); SetShortcut(ModConvertCombo,convert); SetShortcut(ModToolsCombo,tools); SetShortcut(ModActionsCombo,actions); UpdateShortcutFeedback(); }
    private void RestoreShortcuts_Click(object sender,RoutedEventArgs e) { CancelRecording(); RestoreSavedShortcuts(); UpdateShortcutFeedback(); }
    private void Shortcuts_Changed(object sender,SelectionChangedEventArgs e) { if(_ready) UpdateShortcutFeedback(); }
    private void UpdateShortcutFeedback()
    {
        if(!_ready)return;
        var values=ShortcutBoxes.Select(Value).ToArray();
        string? error=DragShortcuts.Validate(values);
        SaveButton.IsEnabled=error==null && !_recording.HasValue;
        ShortcutFeedback.SetResourceReference(TextBlock.ForegroundProperty,error==null?"MutedBrush":"ErrorBrush");
        ShortcutFeedback.Text=error ?? (values.Any(v=>v is "Ctrl" or "Shift" or "Alt" or "Ctrl+Shift")
            ? "Explorer also uses these modifiers for copy, move or shortcuts. Use the Windows-friendly preset to leave them available."
            : "Shortcuts are distinct. They work during a drag; normal typing stays unchanged.");
    }
    private void Record_Click(object sender,RoutedEventArgs e) => BeginRecording(int.Parse(((Button)sender).Tag.ToString()!));
    private void TestShortcut_Click(object sender,RoutedEventArgs e) => BeginRecording(-1);
    private void BeginRecording(int index)
    {
        _recording=index; _recordKeys.Clear();
        ShortcutTestText.Text=index<0?"Press a shortcut to check its assignment. Esc cancels.":"Recording: press your shortcut. Release modifiers to finish. Esc cancels.";
        SaveButton.IsEnabled=false;
    }
    private void CancelRecording()
    {
        if(!_recording.HasValue)return;
        _recording=null;_recordKeys.Clear();
        ShortcutTestText.Text="Check which wheel a shortcut opens, without dragging files.";
        UpdateShortcutFeedback();
    }
    private static Key ActualKey(KeyEventArgs e) => e.Key==Key.System?e.SystemKey:e.Key;
    private void Shortcut_KeyDown(object sender,KeyEventArgs e)
    {
        if(!_recording.HasValue)return;
        e.Handled=true; var key=ActualKey(e);
        if(key==Key.Escape){CancelRecording();return;}
        if(e.IsRepeat)return;
        // Include modifiers already held when Record was selected.
        if(Keyboard.Modifiers.HasFlag(ModifierKeys.Control))_recordKeys.Add(0x11);
        if(Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))_recordKeys.Add(0x12);
        if(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))_recordKeys.Add(0x10);
        int vk=KeyInterop.VirtualKeyFromKey(key);
        _recordKeys.Add(vk);
        if(!DragShortcuts.IsModifier(vk))FinishRecording();
    }
    private void Shortcut_KeyUp(object sender,KeyEventArgs e)
    {
        if(!_recording.HasValue)return;
        e.Handled=true;
        if(_recordKeys.Count>0)FinishRecording();
    }
    private void FinishRecording()
    {
        int index=_recording!.Value;
        string? shortcut=DragShortcuts.FromVirtualKeys(_recordKeys);
        _recording=null;_recordKeys.Clear();
        if(shortcut==null)ShortcutTestText.Text="Unavailable. Use F1–F12, modifier keys, or a modified letter/number. Windows keys and reserved commands are excluded.";
        else if(index>=0){SetShortcut(ShortcutBoxes[index],shortcut);ShortcutTestText.Text=$"Recorded {shortcut}. Save preferences to apply it.";}
        else
        {
            var draft=new AppSettings {ModifierKeyConversion=Value(ModConvertCombo),ModifierKeyTools=Value(ModToolsCombo),ModifierKeyActions=Value(ModActionsCombo)};
            var mode=DragShortcuts.Match(draft,shortcut);
            ShortcutTestText.Text=DragShortcuts.Validate(ShortcutBoxes.Select(Value)) is { } conflict?conflict:
                mode.HasValue?$"{shortcut} → {mode.Value switch { WheelType.Conversions=>"Convert formats",WheelType.Tools=>"Editing tools",_=>"File actions" }} (during a drag).":$"{shortcut} has no wheel assigned.";
        }
        UpdateShortcutFeedback();
    }
    private void Browse_Click(object sender,RoutedEventArgs e)
    {
        var dialog=new OpenFolderDialog { Title="Choose an output folder" };
        if(dialog.ShowDialog(this)==true) {OutputFolderText.Text=dialog.FolderName;RadioCustomDir.IsChecked=true;}
    }
    private void Save_Click(object sender,RoutedEventArgs e)
    {
        string[] keys={Value(ModConvertCombo),Value(ModToolsCombo),Value(ModActionsCombo)};
        if(DragShortcuts.Validate(keys) is { } shortcutError) {ValidationText.Text=shortcutError;return;}
        if(RadioCustomDir.IsChecked==true && !Path.IsPathFullyQualified(OutputFolderText.Text.Trim())) {SettingsTabs.SelectedItem=OutputTab;ValidationText.Text="Choose an absolute output folder.";OutputFolderText.Focus();return;}
        var s=_settingsService.Settings;
        s.StartWithWindows=StartWithWinCheck.IsChecked==true;s.SoundFeedback=SoundCheck.IsChecked==true;s.GlobalHookEnabled=HooksCheck.IsChecked==true;
        s.ModifierKeyConversion=keys[0];s.ModifierKeyTools=keys[1];s.ModifierKeyActions=keys[2];s.Theme=Value(ThemeCombo);
        s.OutputMode=RadioCustomDir.IsChecked==true?OutputFolderMode.CustomDirectory:OutputFolderMode.SameAsSource;s.CustomOutputDirectory=OutputFolderText.Text.Trim();s.ConflictMode=ConflictResolution.AutoRenameWithNumber;
        s.ContextMenuEnabled=ContextMenuCheck.IsChecked==true;
        s.RememberActivity=RememberCheck.IsChecked==true;s.ShowProgressPanel=ProgressCheck.IsChecked==true;
        s.MaxConcurrentJobs=int.Parse(Value(ParallelCombo));
        bool preview=Environment.GetCommandLineArgs().Contains("--preview");
        if(!_settingsService.Save(updateStartup: !preview)) {ValidationText.Text="Could not save preferences: "+_settingsService.LastError;return;}
        SoundService.SoundEnabled=s.SoundFeedback;ThemeService.Apply(s.Theme);
        if(!preview) {if(s.ContextMenuEnabled)ContextMenuHelper.InstallContextMenu();else ContextMenuHelper.UninstallContextMenu();}
        DialogResult=true;
    }
}

