using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using ImageMagick;
using Fliquora.Core.Converters;
using Fliquora.Core.Models;
using Fliquora.Desktop.UI;
using Path=System.Windows.Shapes.Path;

namespace Fliquora.Desktop.Views;
public sealed class CropWindow : Window
{
    private readonly Canvas _canvas=new(){ClipToBounds=true,Background=Brushes.Transparent,MinHeight=220,Cursor=Cursors.Cross};
    private readonly Image _image=new(){IsHitTestVisible=false};
    private readonly Path _shade=new(){Fill=new SolidColorBrush(Color.FromArgb(150,0,0,0)),IsHitTestVisible=false};
    private readonly Rectangle _frame=new(){StrokeThickness=2,IsHitTestVisible=false};
    private readonly TextBlock _dimensions=new(),_message=new();
    private readonly ComboBox _ratio=new();
    private readonly Button _save;
    private Rect _imageRect,_selection=new(0,0,1,1),_initial;
    private Point _anchor;
    private bool _moving,_loaded,_drawNew;
    private uint _width,_height;
    public WheelTarget Result {get;}
    public CropWindow(IReadOnlyList<string> files,WheelTarget target)
    {
        bool pdf=PdfConverter.IsPdf(files[0]);
        Result=target.Copy();Title=pdf?"Fliquora — Crop PDF":"Fliquora — Crop images";Width=960;Height=720;MinWidth=720;MinHeight=540;WindowStartupLocation=WindowStartupLocation.CenterOwner;WindowFinish.Attach(this);
        var root=new Grid{Margin=new Thickness(26)};root.RowDefinitions.Add(new(){Height=GridLength.Auto});root.RowDefinitions.Add(new());root.RowDefinitions.Add(new(){Height=GridLength.Auto});Content=root;
        var header=new StackPanel{Margin=new Thickness(0,0,0,18)};header.Children.Add(new TextBlock{Text="Make the frame yours.",FontSize=25,FontWeight=FontWeights.SemiBold});
        header.Children.Add(new TextBlock{Text=pdf?"Draw on the first page. The same relative crop applies to every page of the selected PDFs.":files.Count>1?$"Draw a region on the first image · the same relative region applies to {files.Count} images":"Drag to draw a crop. Drag inside it to reposition. Draw outside it to start again.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,0)});root.Children.Add(header);
        var body=new Grid();body.ColumnDefinitions.Add(new());body.ColumnDefinitions.Add(new(){Width=new GridLength(210)});Grid.SetRow(body,1);root.Children.Add(body);
        var border=new Border{CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(1),Margin=new Thickness(0,0,22,0),Child=_canvas};border.SetResourceReference(Border.BackgroundProperty,"PanelBrush");border.SetResourceReference(Border.BorderBrushProperty,"BorderBrush");body.Children.Add(border);
        _canvas.Children.Add(_image);_canvas.Children.Add(_shade);_canvas.Children.Add(_frame);_frame.SetResourceReference(Shape.StrokeProperty,"AccentBrush");
        _canvas.SizeChanged+=(_,_)=>LayoutPreview();_canvas.MouseLeftButtonDown+=Start;_canvas.MouseMove+=Move;_canvas.MouseLeftButtonUp+=End;
        var options=new StackPanel();Grid.SetColumn(options,1);body.Children.Add(options);
        options.Children.Add(new TextBlock{Text="Aspect ratio",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,12)});
        foreach(string label in new[]{"Free selection","Square · 1:1","Photo · 4:3","Wide · 16:9","Portrait · 3:4"})_ratio.Items.Add(new ComboBoxItem{Content=label});
        _ratio.SelectedIndex=0;options.Children.Add(_ratio);_ratio.SelectionChanged+=(_,_)=>ResetSelection();
        var reset=new Button{Content="Reset selection",Margin=new Thickness(0,16,0,0)};reset.Click+=(_,_)=>ResetSelection();options.Children.Add(reset);
        var draw=new Button{Content="Draw a new crop",Margin=new Thickness(0,8,0,0)};draw.Click+=(_,_)=>{_drawNew=true;_message.Text="Drag anywhere on the image to draw your new crop.";};options.Children.Add(draw);
        _dimensions.TextWrapping=TextWrapping.Wrap;_dimensions.Margin=new Thickness(0,22,0,0);options.Children.Add(_dimensions);
        var note=new TextBlock{Text=pdf&&target.Id=="cropPDF"?"PDF crop hides margins while keeping selectable text. Hidden content remains in the file: this is not redaction. Originals stay untouched.":"The dimmed area is removed from the new image. Originals stay untouched. Presets constrain the shape; you choose its position.",TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,16,0,0)};note.SetResourceReference(TextBlock.ForegroundProperty,"MutedBrush");options.Children.Add(note);
        var footer=new Grid{Margin=new Thickness(0,20,0,0)};footer.ColumnDefinitions.Add(new());footer.ColumnDefinitions.Add(new(){Width=GridLength.Auto});footer.ColumnDefinitions.Add(new(){Width=GridLength.Auto});Grid.SetRow(footer,2);root.Children.Add(footer);_message.TextWrapping=TextWrapping.Wrap;footer.Children.Add(_message);
        var cancel=new Button{Content="Cancel",IsCancel=true,Margin=new Thickness(8,0,8,0)};Grid.SetColumn(cancel,1);footer.Children.Add(cancel);
        _save=new Button{Content=target.Id=="scanPDF"?"Use this crop":pdf?"Save cropped PDF":files.Count>1?"Crop selected images":"Save cropped copy",IsEnabled=false,IsDefault=true,Style=(Style)FindResource("PrimaryButton")};Grid.SetColumn(_save,2);footer.Children.Add(_save);
        _save.Click+=(_,_)=>{WriteSelection();DialogResult=true;};
        Loaded+=async(_,_)=>
        {
            try
            {
                var data=await Task.Run(()=>{using var image=DocumentScan.ReadPreview(files[0]);uint w=image.Width,h=image.Height;image.Thumbnail(1400,1400);return(w,h,bytes:image.ToByteArray(MagickFormat.Png));});
                if(!IsLoaded)return;_width=data.w;_height=data.h;
                using var stream=new MemoryStream(data.bytes);var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.StreamSource=stream;bitmap.EndInit();bitmap.Freeze();_image.Source=bitmap;_loaded=true;ResetSelection();
            }
            catch(Exception ex){_message.Text=ex.Message;}
        };
    }
    private double Aspect=>_ratio.SelectedIndex switch{1=>1,2=>4d/3,3=>16d/9,4=>3d/4,_=>0};
    private void ResetSelection()
    {
        if(!_loaded)return;
        _selection=Aspect==0?new Rect(.08,.08,.84,.84):Fit(Aspect);
        Draw();
    }
    private Rect Fit(double aspect)
    {
        double w=.84,h=w*_width/_height/aspect;if(h>.84){h=.84;w=h*_height/_width*aspect;}
        return new Rect((1-w)/2,(1-h)/2,w,h);
    }
    private void LayoutPreview()
    {
        if(!_loaded)return;
        double scale=Math.Min(Math.Max(1,_canvas.ActualWidth-24)/_width,Math.Max(1,_canvas.ActualHeight-24)/_height);
        _imageRect=new Rect((_canvas.ActualWidth-_width*scale)/2,(_canvas.ActualHeight-_height*scale)/2,_width*scale,_height*scale);
        Canvas.SetLeft(_image,_imageRect.X);Canvas.SetTop(_image,_imageRect.Y);_image.Width=_imageRect.Width;_image.Height=_imageRect.Height;Draw();
    }
    private Point Relative(Point p)=>new(Math.Clamp((p.X-_imageRect.X)/_imageRect.Width,0,1),Math.Clamp((p.Y-_imageRect.Y)/_imageRect.Height,0,1));
    private void Start(object sender,MouseButtonEventArgs e)
    {
        if(!_loaded||!_imageRect.Contains(e.GetPosition(_canvas)))return;
        _anchor=Relative(e.GetPosition(_canvas));_initial=_selection;_moving=!_drawNew&&_selection.Contains(_anchor);
        _canvas.CaptureMouse();e.Handled=true;
    }
    private void Move(object sender,MouseEventArgs e)
    {
        if(!_canvas.IsMouseCaptured)return;
        var p=Relative(e.GetPosition(_canvas));
        if(_moving)_selection=new Rect(Math.Clamp(_initial.X+p.X-_anchor.X,0,1-_initial.Width),Math.Clamp(_initial.Y+p.Y-_anchor.Y,0,1-_initial.Height),_initial.Width,_initial.Height);
        else
        {
            double w=Math.Abs(p.X-_anchor.X),h=Math.Abs(p.Y-_anchor.Y);
            if(Aspect>0){double normalized=Aspect*_height/_width;w=Math.Min(w,h*normalized);h=w/normalized;}
            _selection=new Rect(p.X<_anchor.X?_anchor.X-w:_anchor.X,p.Y<_anchor.Y?_anchor.Y-h:_anchor.Y,w,h);
        }
        Draw();
    }
    private void End(object sender,MouseButtonEventArgs e){if(_canvas.IsMouseCaptured){_canvas.ReleaseMouseCapture();_drawNew=false;_message.Text="";e.Handled=true;}}
    private void WriteSelection(){Result.CropLeft=_selection.X;Result.CropTop=_selection.Y;Result.CropWidth=_selection.Width;Result.CropHeight=_selection.Height;}
    private void Draw()
    {
        if(!_loaded)return;
        if(_imageRect.Width<=0){LayoutPreview();return;}
        var region=new Rect(_imageRect.X+_selection.X*_imageRect.Width,_imageRect.Y+_selection.Y*_imageRect.Height,_selection.Width*_imageRect.Width,_selection.Height*_imageRect.Height);
        _shade.Data=new CombinedGeometry(GeometryCombineMode.Exclude,new RectangleGeometry(_imageRect),new RectangleGeometry(region));
        Canvas.SetLeft(_frame,region.X);Canvas.SetTop(_frame,region.Y);_frame.Width=region.Width;_frame.Height=region.Height;
        _save.IsEnabled=_selection.Width*_width>=1&&_selection.Height*_height>=1;
        if(_save.IsEnabled){WriteSelection();var pixels=ImageCrop.Pixels(_width,_height,Result);_dimensions.Text=$"Selection: {pixels.Width} × {pixels.Height} px\nPosition: {pixels.X}, {pixels.Y}\nOriginal: {_width} × {_height} px";}
    }
}

