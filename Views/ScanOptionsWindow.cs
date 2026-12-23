using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ImageMagick;
using Fliquora.Core.Converters;
using Fliquora.Core.Models;
using Fliquora.Desktop.UI;

namespace Fliquora.Desktop.Views;

public sealed class ScanOptionsWindow : Window
{
    private readonly ComboBox _mode=new();
    private readonly CheckBox _deskew=new(){Content="Straighten tilted text",IsChecked=true,Margin=new Thickness(0,18,0,0)};
    private readonly CheckBox _edges = new() { Content = "Find the paper edges", IsChecked = true }, _shadows = new() { Content = "Reduce paper shadows", IsChecked = true }, _ocr = new() { Content = "Let me search and copy the text", IsChecked = true, ToolTip = "Recognize text locally with OCR. Check the result for recognition mistakes." };
    private readonly ComboBox _language = WorkflowForms.Choices(new[] { "Arabic + English", "English", "Arabic" });
    private readonly Image _before=new(){Stretch=Stretch.Uniform},_after=new(){Stretch=Stretch.Uniform};
    private readonly TextBlock _message=new(){TextWrapping=TextWrapping.Wrap};
    private readonly Button _apply;
    private byte[]? _source;
    private int _version;
    public WheelTarget Result {get;}
    public ScanOptionsWindow(IReadOnlyList<string> files,WheelTarget target)
    {
        Result=target.Copy();Title="Fliquora — Scan & OCR";Width=940;Height=740;MinWidth=760;MinHeight=580;WindowStartupLocation=WindowStartupLocation.CenterOwner;WindowFinish.Attach(this);
        var root=new Grid{Margin=new Thickness(26)};root.RowDefinitions.Add(new(){Height=GridLength.Auto});root.RowDefinitions.Add(new());root.RowDefinitions.Add(new(){Height=GridLength.Auto});Content=root;
        var header=new StackPanel();header.Children.Add(new TextBlock{Text="Turn paper photos into a clear PDF.",FontSize=25,FontWeight=FontWeights.SemiBold});header.Children.Add(new TextBlock{Text="Clean the pages, straighten them, and optionally add text you can search and copy. Several photos become one PDF.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,18)});root.Children.Add(header);
        var body=new Grid();body.ColumnDefinitions.Add(new());body.ColumnDefinitions.Add(new(){Width=new GridLength(245)});Grid.SetRow(body,1);root.Children.Add(body);
        var previews=new Grid{Margin=new Thickness(0,0,22,0)};previews.ColumnDefinitions.Add(new());previews.ColumnDefinitions.Add(new());body.Children.Add(previews);
        void Preview(string title,Image image,int column)
        {
            var panel=new DockPanel{Margin=new Thickness(column==0?0:6,0,column==0?6:0,0)};Grid.SetColumn(panel,column);previews.Children.Add(panel);
            var label=new TextBlock{Text=title,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,10)};DockPanel.SetDock(label,Dock.Top);panel.Children.Add(label);
            var border=new Border{Child=image,Padding=new Thickness(6),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10)};border.SetResourceReference(Border.BorderBrushProperty,"BorderBrush");border.SetResourceReference(Border.BackgroundProperty,"PanelBrush");panel.Children.Add(border);
        }
        Preview("Original · first page",_before,0);Preview("Scan preview",_after,1);
        var options=new StackPanel();var optionScroll = new ScrollViewer { Content = options, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0,0,8,0) };Grid.SetColumn(optionScroll,1);body.Children.Add(optionScroll);options.Children.Add(new TextBlock{Text="Document style",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,10)});
        foreach(var (id,label) in new[]{("color","Color"),("gray","Grayscale"),("bw","Black & white")})_mode.Items.Add(new ComboBoxItem{Tag=id,Content=label});_mode.SelectedIndex=1;options.Children.Add(_mode);options.Children.Add(_deskew);
        options.Children.Add(_edges); options.Children.Add(_shadows); options.Children.Add(_ocr);
        WorkflowForms.Label(options, "Language on your pages", _language);
        _ocr.IsEnabled = OcrService.Available; if (!_ocr.IsEnabled) _ocr.IsChecked = false;
        var corners = WorkflowForms.Button("Adjust four corners…", async () => { if (_source == null) return; double[]? detected = Result.ScanCorners ?? await Task.Run(() => { using var image = new MagickImage(_source); return DocumentPerspective.Detect(image); }); var dialog = new PerspectiveWindow(_source, detected) { Owner = this }; if (dialog.ShowDialog() == true) { Result.ScanCorners = dialog.Corners.ToArray(); await RefreshPreview(); } }); options.Children.Add(corners);
        options.Children.Add(WorkflowForms.Button("Reset to automatic edges", async () => { Result.ScanCorners = null; _edges.IsChecked = true; await RefreshPreview(); }));
        var crop=new Button{Content="Choose crop…",Margin=new Thickness(0,20,0,0)};options.Children.Add(crop);crop.Click+=async(_,_)=>{var dialog=new CropWindow(files,Result){Owner=this};if(dialog.ShowDialog()==true){Result.CropLeft=dialog.Result.CropLeft;Result.CropTop=dialog.Result.CropTop;Result.CropWidth=dialog.Result.CropWidth;Result.CropHeight=dialog.Result.CropHeight;await RefreshPreview();}};
        var reset=new Button{Content="Use full page",Margin=new Thickness(0,8,0,0)};options.Children.Add(reset);reset.Click+=async(_,_)=>{Result.CropLeft=Result.CropTop=Result.CropWidth=Result.CropHeight=null;await RefreshPreview();};
        options.Children.Add(new TextBlock{Text="PDF pages render at 200 DPI. OCR adds a selectable text layer; recognition can be wrong. Without confident edge detection the page keeps its frame. Manual corners apply proportionally to all pages. No camera capture. Cancellation is checked between OCR pages.",TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,20,0,0)});
        var footer=new Grid{Margin=new Thickness(0,20,0,0)};footer.ColumnDefinitions.Add(new());footer.ColumnDefinitions.Add(new(){Width=GridLength.Auto});footer.ColumnDefinitions.Add(new(){Width=GridLength.Auto});Grid.SetRow(footer,2);root.Children.Add(footer);footer.Children.Add(_message);
        var cancel=new Button{Content="Cancel",IsCancel=true,Margin=new Thickness(12,0,8,0)};Grid.SetColumn(cancel,1);footer.Children.Add(cancel);
        _apply=new Button{Content="Create scan PDF",IsDefault=true,IsEnabled=false,Style=(Style)FindResource("PrimaryButton")};Grid.SetColumn(_apply,2);footer.Children.Add(_apply);_apply.Click+=(_,_)=>DialogResult=true;
        _mode.SelectionChanged+=async(_,_)=>await RefreshPreview();_deskew.Checked+=async(_,_)=>await RefreshPreview();_deskew.Unchecked+=async(_,_)=>await RefreshPreview();
        foreach (var check in new[] { _edges, _shadows, _ocr }) { check.Checked += async (_, _) => await RefreshPreview(); check.Unchecked += async (_, _) => await RefreshPreview(); }
        _language.SelectionChanged += async (_, _) => await RefreshPreview();
        Loaded+=async(_,_)=>
        {
            _message.Text="Reading preview…";
            try
            {
                var bytes=await Task.Run(()=>{using var image=DocumentScan.ReadPreview(files[0]);image.Thumbnail(1400,1400);return image.ToByteArray(MagickFormat.Png);});
                if(!IsLoaded)return;_source=bytes;_before.Source=Bitmap(bytes);await RefreshPreview();
            }
            catch(Exception ex){_message.Text=ex.Message;}
        };
        Closed+=(_,_)=>{_version++;_source=null;};
    }
    private async Task RefreshPreview()
    {
        if(_source==null||!IsLoaded)return;
        Result.ScanMode=(_mode.SelectedItem as ComboBoxItem)?.Tag as string??"gray";Result.ScanDeskew=_deskew.IsChecked==true;
        Result.ScanAutoPerspective = _edges.IsChecked == true; Result.ScanCleanShadows = _shadows.IsChecked == true; Result.ScanOcr = _ocr.IsChecked == true; Result.OcrLanguage = (string)_language.SelectedItem switch { "English" => "eng", "Arabic" => "ara", _ => "ara+eng" };
        int version=++_version;byte[] source=_source;var settings=Result.Copy();_apply.IsEnabled=false;_message.Text="Updating preview…";
        try
        {
            var bytes=await Task.Run(()=>{using var image=new MagickImage(source);DocumentScan.Apply(image,settings);return image.ToByteArray(MagickFormat.Png);});
            if(version!=_version||!IsLoaded)return;_after.Source=Bitmap(bytes);_apply.IsEnabled=true;_message.Text=Result.ScanOcr ? "Image preview · OCR runs when you create the PDF. Review recognized text afterward." : "Image-only PDF preview · originals are kept.";
        }
        catch(Exception ex){if(version==_version)_message.Text=ex.Message;}
    }
    private static BitmapImage Bitmap(byte[] bytes)
    {
        using var stream=new MemoryStream(bytes);var image=new BitmapImage();image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.StreamSource=stream;image.EndInit();image.Freeze();return image;
    }
}
