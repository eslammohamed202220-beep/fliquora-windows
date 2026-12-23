using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Fliquora.Desktop.Printing;
using Fliquora.Desktop.UI;

namespace Fliquora.Desktop.Views;

public sealed partial class PrintDeskWindow
{
    private readonly CheckBox _individual = new() { Content = "Customize selected files" };
    private readonly TextBlock _error = WorkflowForms.Text("",12);
    private string? _previewFile;
    private Button? _addFiles;
    private readonly Dictionary<int,Button> _layoutButtons=new();
    public PrintDeskWindow(IEnumerable<string> files,string mode="print",string? stateDirectory=null)
    {
        _initial=files.ToArray();_mode=mode;_profiles=new(stateDirectory);
        Title="Fliquora — Print";Width=1190;Height=790;MinWidth=920;MinHeight=600;MaxWidth=1600;MaxHeight=1100;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;AllowDrop=true;WindowFinish.Attach(this);SourceInitialized+=(_,_)=>ScreenPlacement.FitAndCenter(this);
        var root=new Grid {Margin=new Thickness(24)};Content=root;
        root.RowDefinitions.Add(new(){Height=GridLength.Auto});root.RowDefinitions.Add(new());root.RowDefinitions.Add(new(){Height=GridLength.Auto});
        var header=new DockPanel {Margin=new Thickness(0,0,0,18)};root.Children.Add(header);
        var title=new StackPanel {Width=270};title.Children.Add(WorkflowForms.Text("Print",27));title.Children.Add(WorkflowForms.Text("Add files. Choose your setup. Print.",13,true));header.Children.Add(title);
        var devices=new StackPanel {Margin=new Thickness(20,0,0,0)};devices.Children.Add(WorkflowForms.Text("Printer",12,true));var printerRow=new DockPanel();devices.Children.Add(printerRow);
        var refresh=WorkflowForms.Button("Refresh",async()=>await RefreshPrinters());DockPanel.SetDock(refresh,Dock.Right);printerRow.Children.Add(refresh);_printer.MinWidth=180;_printer.ToolTip="Choose a Windows printer";printerRow.Children.Add(_printer);header.Children.Add(devices);
        var body=new Grid();body.ColumnDefinitions.Add(new(){Width=new GridLength(255)});body.ColumnDefinitions.Add(new());body.ColumnDefinitions.Add(new(){Width=new GridLength(285)});Grid.SetRow(body,1);root.Children.Add(body);
        var queue=new Grid {Margin=new Thickness(0,0,16,0)};queue.RowDefinitions.Add(new(){Height=GridLength.Auto});queue.RowDefinitions.Add(new(){Height=GridLength.Auto});queue.RowDefinitions.Add(new());queue.RowDefinitions.Add(new(){Height=GridLength.Auto});body.Children.Add(queue);
        var fileHeader=new DockPanel();fileHeader.Children.Add(WorkflowForms.Text("Files",16));var add=WorkflowForms.Button("Add files…",async()=>{if(_busy)return;var picker=new OpenFileDialog{Multiselect=true,Filter="Print files|*.pdf;*.docx;*.pptx;*.xlsx;*.jpg;*.jpeg;*.png;*.webp;*.heic;*.avif;*.bmp;*.tif;*.tiff;*.gif;*.ico"};if(picker.ShowDialog(this)==true)await AddFiles(picker.FileNames);});_addFiles=add;DockPanel.SetDock(add,Dock.Right);fileHeader.Children.Add(add);queue.Children.Add(fileHeader);
        _groups.Visibility=Visibility.Collapsed;var groupScroll=new ScrollViewer {Content=_groups,MaxHeight=85,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};Grid.SetRow(groupScroll,1);queue.Children.Add(groupScroll);
        _files.SetResourceReference(StyleProperty,"WorkflowList");_files.SelectionMode=SelectionMode.Single;_files.HorizontalContentAlignment=HorizontalAlignment.Stretch;Grid.SetRow(_files,2);queue.Children.Add(_files);
        _files.SelectionChanged+=(_,_)=>
        {
            if(_rendering||_syncSelection)return;_syncSelection=true;
            var rows=_files.Items.OfType<ListBoxItem>().Where(row=>row.IsSelected).ToArray();_previewFile=(rows.FirstOrDefault()?.Tag as PrintBatchItem)?.Id;
            _selected.Clear();foreach(var item in _batch.Items.Where(i=>!i.Sent&&!i.NeedsReview&&(_individual.IsChecked!=true||rows.Any(row=>ReferenceEquals(row.Tag,i)))))_selected.Add(item.Id);
            foreach(var pair in _checks)pair.Value.IsChecked=_selected.Contains(pair.Key);_syncSelection=false;SelectionChanged();
        };
        var queueFooter=new StackPanel {Margin=new Thickness(0,12,0,0)};Grid.SetRow(queueFooter,3);queue.Children.Add(queueFooter);queueFooter.Children.Add(_count);
        var fileButtons=new WrapPanel();_commands.Children.Add(WorkflowForms.Button("Remove",RemoveSelected));
        var more=WorkflowForms.Button("File options",()=>{});var menu=new ContextMenu();void Item(string name,Action action){var item=new MenuItem{Header=name};item.Click+=(_,_)=>action();menu.Items.Add(item);}Item("Move up",()=>Move(-1));Item("Move down",()=>Move(1));Item("Select all",()=>SelectItems(_batch.Items.Where(i=>!i.Sent&&!i.NeedsReview)));Item("Allow reprint…",ResetSelected);more.Click+=(_,_)=>{menu.PlacementTarget=more;menu.IsOpen=true;};_commands.Children.Add(more);fileButtons.Children.Add(_commands);queueFooter.Children.Add(fileButtons);
        _individual.FontSize=12;_individual.Margin=new Thickness(0,8,0,0);_individual.ToolTip="Off: the same settings apply to every file. On: select files to give them different settings.";queueFooter.Children.Add(_individual);
        _individual.Checked+=(_,_)=>ChangeSelectionMode();_individual.Unchecked+=(_,_)=>ChangeSelectionMode();
        var previewArea=new Grid {Margin=new Thickness(0,0,18,0)};previewArea.RowDefinitions.Add(new());previewArea.RowDefinitions.Add(new(){Height=GridLength.Auto});Grid.SetColumn(previewArea,1);body.Children.Add(previewArea);
        _preview.MaxHeight=double.PositiveInfinity;previewArea.Children.Add(new Border {Background=Brushes.White,BorderBrush=Brushes.LightGray,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Padding=new Thickness(12),Child=_preview});
        var pager=new DockPanel {Margin=new Thickness(0,10,0,0)};Grid.SetRow(pager,1);previewArea.Children.Add(pager);var pageButtons=new StackPanel {Orientation=Orientation.Horizontal};pageButtons.Children.Add(_previous);pageButtons.Children.Add(_next);DockPanel.SetDock(pageButtons,Dock.Right);pager.Children.Add(pageButtons);pager.Children.Add(_previewLabel);
        var settingsScroll=new ScrollViewer {Content=_editor,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Padding=new Thickness(0,0,8,0)};Grid.SetColumn(settingsScroll,2);body.Children.Add(settingsScroll);
        _selectionInfo.FontWeight=FontWeights.SemiBold;_selectionInfo.FontSize=15;_editor.Children.Add(_selectionInfo);
        var layouts=new System.Windows.Controls.Primitives.UniformGrid {Columns=2};foreach(var entry in new[]{("Normal",0),("2 per side",1),("4 per side",2),("Booklet",3)}){var button=WorkflowForms.Button(entry.Item1,()=>Quick(entry.Item2));button.Margin=new Thickness(0,0,6,6);button.FontSize=13;_layoutButtons[entry.Item2]=button;layouts.Children.Add(button);}_editor.Children.Add(layouts);_editor.Children.Add(_guidance);
        void Field(StackPanel panel,string name,FrameworkElement input){var label=WorkflowForms.Text(name,12,true);label.Margin=new Thickness(0,10,0,5);panel.Children.Add(label);input.Height=38;input.Margin=new Thickness(0,0,0,3);if(input is TextBox box)box.Padding=new Thickness(9,6,9,6);panel.Children.Add(input);}
        Field(_editor,"Copies",_copies);Field(_editor,"Color",_color);Field(_editor,"Print sides",_sides);Field(_editor,"Pages · leave blank for all",_range);_range.ToolTip="Pages in each file, for example 1-3,5";
        _error.SetResourceReference(TextBlock.ForegroundProperty,"ErrorBrush");_error.Margin=new Thickness(0,6,0,0);_editor.Children.Add(_error);
        var advanced=new StackPanel();Field(advanced,"Layout",_layout);Field(advanced,"Paper size",_paper);Field(advanced,"Orientation",_orientation);Field(advanced,"Page filter",_subset);advanced.Children.Add(_reverse);advanced.Children.Add(_numbers);Field(advanced,"Booklet binding",_binding);Field(advanced,"Render quality",_quality);advanced.Children.Add(_actualSize);
        Field(advanced,"Saved setup",_presets);advanced.Children.Add(WorkflowForms.Button("Use preset",UsePreset));Field(advanced,"Name this setup",_presetName);advanced.Children.Add(WorkflowForms.Button("Save current setup",SavePreset));
        _editor.Children.Add(new Expander {Header="More settings",Content=advanced,Margin=new Thickness(0,16,0,0)});
        var footer=new DockPanel {Margin=new Thickness(0,18,0,0)};Grid.SetRow(footer,2);root.Children.Add(footer);var actions=new StackPanel {Orientation=Orientation.Horizontal};_send.Content="Print all files";actions.Children.Add(_close);actions.Children.Add(_send);DockPanel.SetDock(actions,Dock.Right);footer.Children.Add(actions);_status.MaxHeight=52;_status.VerticalAlignment=VerticalAlignment.Center;footer.Children.Add(_status);
        _send.IsEnabled=false;_send.Click+=async(_,_)=>await Send();_close.Click+=(_,_)=>{if(_busy)_sending?.Cancel();else Close();};
        _previous.Click+=(_,_)=>{_previewSide=Math.Max(0,_previewSide-1);PreviewSoon(false);};_next.Click+=(_,_)=>{_previewSide++;PreviewSoon(false);};
        _printer.SelectionChanged+=(_,_)=>{if(!_loading)DeviceChanged();};_paper.SelectionChanged+=(_,_)=>{if(!_loading)PreviewSoon();};
        foreach(var combo in new[]{_layout,_color,_sides,_orientation,_subset,_binding,_quality})combo.SelectionChanged+=(_,_)=>{if(_loading)return;if(ReferenceEquals(combo,_layout)&&_layout.SelectedIndex==3){_loading=true;_orientation.SelectedIndex=1;if(_sides.Items.Contains("Two-sided · short edge"))_sides.SelectedItem="Two-sided · short edge";_loading=false;}SettingsChanged();};
        foreach(var text in new[]{_copies,_range})text.TextChanged+=(_,_)=>SettingsChanged();
        foreach(var check in new[]{_numbers,_reverse,_actualSize}){check.Checked+=(_,_)=>SettingsChanged();check.Unchecked+=(_,_)=>SettingsChanged();}
        _previewTimer.Tick+=(_,_)=>{_previewTimer.Stop();var task=Preview(_previewVersion);_tasks.RemoveAll(t=>t.IsCompleted);_tasks.Add(task);};
        DragOver+=(_,e)=>{e.Handled=true;e.Effects=!_busy&&e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;};Drop+=async(_,e)=>{e.Handled=true;if(!_busy&&e.Data.GetData(DataFormats.FileDrop)is string[] paths)await AddFiles(paths);};
        Loaded+=async(_,_)=>{await RefreshPrinters();if(_closed)return;SetControls(_profiles.Last,true);if(_mode=="printBW")_color.SelectedIndex=1;if(_mode is "printTwo" or "printFour")_layout.SelectedIndex=_mode=="printTwo"?1:2;_loading=false;_presets.ItemsSource=_profiles.Presets.Keys.ToArray();await AddFiles(_initial);};
        Closing+=(_,e)=>{if(_busy){e.Cancel=true;_status.Text="Cancel sending and wait for the driver. Already sent pages may still print.";}};
        Closed+=async(_,_)=>{_closed=true;_previewTimer.Stop();_life.Cancel();try{await _preparing;await Task.WhenAll(_tasks);}catch{} _batch.Dispose();_life.Dispose();};
    }
    private void ChangeSelectionMode()
    {
        if(_loading||_busy)return;_groups.Visibility=_individual.IsChecked==true?Visibility.Visible:Visibility.Collapsed;_files.SelectionMode=_individual.IsChecked==true?SelectionMode.Extended:SelectionMode.Single;
        if(_individual.IsChecked==true)SelectItems(_batch.Items.Where(i=>i.Id==_previewFile&&!i.Sent&&!i.NeedsReview));
        else{_selected.Clear();foreach(var item in _batch.Items.Where(i=>!i.Sent&&!i.NeedsReview))_selected.Add(item.Id);ApplySelected();SelectionChanged();}
    }
}
