using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Fliquora.Core.Converters;
using Fliquora.Core.Models;
using Fliquora.Desktop.UI;

namespace Fliquora.Desktop.Views;
public sealed class MediaOptionsWindow : Window
{
    private readonly TextBox _start=new(){Text="0"},_end=new(),_fade=new(){Text="1"};
    private readonly ComboBox _quality=new(),_size=new(),_speed=new(),_bitrate=new();
    private readonly TextBlock _error=new(),_info=new();
    private readonly Button _apply;
    private MediaInfo? _media;
    private readonly CancellationTokenSource _probeCancellation=new();
    public WheelTarget Result {get;}
    public MediaOptionsWindow(IReadOnlyList<string> files,WheelTarget target)
    {
        Result=target.Copy();Title="Fliquora — "+target.Name;Width=540;Height=580;MinHeight=440;ResizeMode=ResizeMode.CanMinimize;WindowStartupLocation=WindowStartupLocation.CenterOwner;WindowFinish.Attach(this);
        var root=new Grid{Margin=new Thickness(28)};root.RowDefinitions.Add(new(){Height=GridLength.Auto});root.RowDefinitions.Add(new());root.RowDefinitions.Add(new(){Height=GridLength.Auto});Content=root;
        var head=new StackPanel();head.Children.Add(new TextBlock{Text=target.Name,FontSize=25,FontWeight=FontWeights.SemiBold});_info.Text="Reading the first media file…";_info.Margin=new Thickness(0,10,0,24);_info.TextWrapping=TextWrapping.Wrap;head.Children.Add(_info);root.Children.Add(head);
        var options=new StackPanel();Grid.SetRow(options,1);root.Children.Add(options);
        void Add(string text,Control control){options.Children.Add(new TextBlock{Text=text,Margin=new Thickness(0,12,0,8)});options.Children.Add(control);}
        if(target.Id=="compressVideo")
        {
            foreach(string quality in new[]{"High quality · CRF 23","Balanced · CRF 28","Smaller file · CRF 33"})_quality.Items.Add(new ComboBoxItem{Content=quality});_quality.SelectedIndex=1;Add("Compression",_quality);
            options.Children.Add(new TextBlock{Text="Creates an H.264 MP4 copy. Size depends on the source; already compressed videos may not shrink.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,18,0,0),FontSize=12});
        }
        if(target.Id is "compressVideo" or "resizeVideo")
        {
            foreach(int size in new[]{360,480,720,1080,2160})_size.Items.Add(new ComboBoxItem{Content=$"{size}p maximum",Tag=size});_size.SelectedIndex=3;Add("Resolution · preserve proportions, never upscale",_size);
        }
        if(target.Id is "trimVideo" or "trimAudio" or "videoSnapshots")Add(target.Id=="videoSnapshots"?"Frame time (seconds)":"Start time (seconds)",_start);
        if(target.Id is "trimVideo" or "trimAudio")Add("End time (seconds)",_end);
        if(target.Id is "changeVideoSpeed" or "changeAudioSpeed")
        {
            foreach(double speed in new[]{.5,.75,1,1.25,1.5,2,2.5,3,4})_speed.Items.Add(new ComboBoxItem{Content=speed.ToString("0.##",CultureInfo.InvariantCulture)+"×",Tag=speed});_speed.SelectedIndex=5;Add("Playback speed · preserve audio pitch",_speed);
        }
        if(target.Id=="compressAudio")
        {
            foreach(int bitrate in new[]{64,96,128,192})_bitrate.Items.Add(new ComboBoxItem{Content=$"{bitrate} kbps",Tag=bitrate});_bitrate.SelectedIndex=2;Add("MP3 bitrate",_bitrate);
            options.Children.Add(new TextBlock{Text="Creates an MP3 copy. Lower bitrates reduce quality; an already compressed source may not shrink.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,18,0,0),FontSize=12});
        }
        if(target.Id=="fadeAudio")Add("Fade in and fade out · seconds each",_fade);
        if(files.Count>1)options.Children.Add(new TextBlock{Text=$"These settings apply to {files.Count} files. Each source is validated separately.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,20,0,0),FontSize=12});
        var footer=new StackPanel();Grid.SetRow(footer,2);root.Children.Add(footer);_error.TextWrapping=TextWrapping.Wrap;_error.SetResourceReference(TextBlock.ForegroundProperty,"ErrorBrush");_error.Margin=new Thickness(0,10,0,14);footer.Children.Add(_error);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};footer.Children.Add(buttons);buttons.Children.Add(new Button{Content="Cancel",IsCancel=true,Margin=new Thickness(0,0,8,0)});
        _apply=new Button{Content="Create a copy",IsDefault=true,IsEnabled=false,Style=(Style)FindResource("PrimaryButton")};buttons.Children.Add(_apply);
        _apply.Click+=(_,_)=>{if(ReadOptions())DialogResult=true;};
        Loaded+=async(_,_)=>
        {
            try{_media=await MediaConverter.ProbeAsync(files[0],_probeCancellation.Token);if(!IsLoaded)return;_info.Text=(_media.HasVideo?$"{_media.Width} × {_media.Height} · ":"Audio · ")+$"{_media.Duration:0.##} seconds · {(_media.HasAudio?"audio included":"no audio track")}";_end.Text=_media.Duration.ToString("0.###",CultureInfo.InvariantCulture);_fade.Text=Math.Min(1,_media.Duration/4).ToString("0.######",CultureInfo.InvariantCulture);_apply.IsEnabled=true;}
            catch(OperationCanceledException){}
            catch(Exception ex){_error.Text=ex.Message;}
        };
        Closed+=(_,_)=>{_probeCancellation.Cancel();_probeCancellation.Dispose();};
    }
    private bool ReadOptions()
    {
        _error.Text="";
        if(Result.Id is "trimVideo" or "trimAudio" or "videoSnapshots")
        {
            if(!double.TryParse(_start.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double start)||!double.IsFinite(start)||start<0||start>=(_media?.Duration??0)){_error.Text="Enter a start time inside this file, in seconds.";return false;}
            Result.MediaStart=start;
        }
        if(Result.Id is "trimVideo" or "trimAudio")
        {
            if(!double.TryParse(_end.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double end)||!double.IsFinite(end)||end<=Result.MediaStart||end>(_media?.Duration??0)){_error.Text="End time must follow the start and stay inside the file.";return false;}Result.MediaEnd=end;
        }
        if(Result.Id=="fadeAudio")
        {
            if(!double.TryParse(_fade.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double fade)||!double.IsFinite(fade)||fade<=0||fade>(_media?.Duration??0)/2){_error.Text="Each fade must be positive and no longer than half the audio duration.";return false;}Result.AudioFadeSeconds=fade;
        }
        Result.AudioBitrate=(_bitrate.SelectedItem as ComboBoxItem)?.Tag is int bitrate?bitrate:128;
        Result.VideoCrf=_quality.SelectedIndex switch{0=>23,2=>33,_=>28};Result.VideoMaxHeight=(_size.SelectedItem as ComboBoxItem)?.Tag is int height?height:1080;
        Result.PlaybackSpeed=(_speed.SelectedItem as ComboBoxItem)?.Tag is double speed?speed:2;return true;
    }
}

