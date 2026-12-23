using System.Windows;
using System.Windows.Media;

namespace Fliquora.Desktop.UI;

public sealed class Icon : FrameworkElement
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind), typeof(string), typeof(Icon), new FrameworkPropertyMetadata("file", FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(nameof(Stroke), typeof(Brush), typeof(Icon), new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));
    public string Kind { get => (string)GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public Brush Stroke { get => (Brush)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    private static readonly Dictionary<string, Geometry> Cache = new();
    protected override Size MeasureOverride(Size availableSize) => new(18, 18);
    protected override void OnRender(DrawingContext dc)
    {
        string data = Kind switch
        {
            "close" => "M6 6L18 18M18 6L6 18",
            "next" => "M9 5L16 12L9 19", "back" => "M15 5L8 12L15 19",
            "check" => "M5 12L10 17L20 6", "error" => "M12 3L22 20H2ZM12 9V13M12 16V17",
            "convert" => "M4 8H20L16 4M20 16H4L8 20",
            "workflow" => "M3 3H9V9H3ZM15 15H21V21H15ZM9 6H15V18M15 18H9M6 9V18H9",
            "print" or "printBW" or "printTwo" or "printFour" => "M6 8V3H18V8M6 17H3V8H21V17H18M6 14H18V22H6ZM17 11H18",
            "targetSize" => "M3 3H21V21H3ZM7 6V11H12M7 11L12 6M17 18V13H12M17 13L12 18",
            "tools" => "M15 4L20 9M3 21L7 20L20 7L17 4L4 17ZM10 5L5 10",
            "actions" => "M14 2L5 14H11L10 22L19 10H13Z",
            "settings" => "M9 3H15L16 7L20 8V15L16 17L15 21H9L8 17L4 15V8L8 7ZM15 12A3 3 0 1 1 9 12A3 3 0 1 1 15 12",
            "image" => "M3 4H21V20H3ZM3 16L9 10L14 15L17 12L21 16M17 8H17.1",
            "pdf" or "wordPDF" or "officePDF" => "M5 3H14L20 9V21H5ZM14 3V9H20M8 15H17M8 18H14",
            "video" => "M3 5H21V19H3ZM10 8L16 12L10 16ZM6 5V19M18 5V19M3 9H6M18 9H21M3 15H6M18 15H21",
            "audio" => "M9 17V5L20 3V15M9 8L20 6M9 17A3 3 0 1 1 3 17A3 3 0 1 1 9 17M20 15A3 3 0 1 1 14 15A3 3 0 1 1 20 15",
            "text" or "wordText" or "wordHtml" or "presentationText" => "M5 3H19V21H5ZM8 7H16M12 7V14M9 14H15M8 18H16",
            "cropImage" or "cropPDF" => "M7 2V17H22M2 7H17V22",
            "scanPDF" => "M3 8V3H8M16 3H21V8M21 16V21H16M8 21H3V16M6 12H18M8 8H16M8 16H16",
            "resize50" or "resizeVideo" => "M9 3H3V9M3 3L9 9M15 21H21V15M21 21L15 15M15 3H21V9M21 3L15 9M9 21H3V15M3 21L9 15",
            "rotateImage" or "rotatePDF" or "rotateVideo" => "M4 10A8 8 0 1 1 5 18M4 4V10H10",
            "flipImage" or "flipVideo" or "flipVerticalVideo" => "M12 3V21M8 6L3 18H8ZM16 6L21 18H16Z",
            "editImage" => "M12 3A9 9 0 1 1 12 21A9 9 0 1 1 12 3M12 3V21M12 7H16M12 11H19M12 15H18",
            "metadata" or "cleanOfficeProperties" => "M3 3H12L22 13L13 22L3 12ZM7 7H7.1M12 11L16 15M16 11L12 15",
            "compress" or "compressVideo" or "compressAudio" => "M4 3H20V21H4ZM8 8L12 12L16 8M12 4V12M8 17H16",
            "zip" => "M5 3H19V21H5ZM11 3V6H14V9H11V12H14V15H10V19H14V15",
            "muteVideo" => "M3 9H7L12 5V19L7 15H3ZM16 9L22 15M22 9L16 15",
            "videoSnapshots" => "M3 7H8L10 4H15L17 7H21V20H3ZM16 13A4 4 0 1 1 8 13A4 4 0 1 1 16 13",
            "changeVideoSpeed" or "changeAudioSpeed" => "M4 5L12 12L4 19ZM12 5L20 12L12 19Z",
            "trimVideo" or "trimAudio" => "M8 3V21M16 3V21M3 7H21M3 17H21",
            "grayscaleVideo" => "M12 3A9 9 0 1 1 12 21A9 9 0 1 1 12 3M12 3V21",
            "contactSheet" or "officeImages" or "slidesPNG" or "slidesJPG" => "M3 3H21V21H3ZM3 9H21M3 15H21M9 3V21M15 3V21",
            "reverseVideo" or "reverseAudio" => "M20 5L12 12L20 19ZM12 5L4 12L12 19Z",
            "sheetsCSV" or "sheetsTSV" or "workbookSummary" or "documentSummary" or "presentationSummary" => "M3 3H21V21H3ZM3 9H21M3 15H21M9 3V21",
            "fadeAudio" => "M3 18L8 7H16L21 18M3 21H21",
            "normalizeAudio" or "monoAudio" => "M3 10V14M7 6V18M12 3V21M17 6V18M21 10V14",
            "mergePDF" => "M4 3V7L12 14L20 7V3M12 14V22M8 18L12 22L16 18",
            "splitPDF" => "M12 2V9L4 17M12 9L20 17M4 12V17H9M15 17H20V12",
            "reversePDF" => "M5 4V20M2 17L5 20L8 17M13 6H22M13 12H19M13 18H16",
            "pagesPDF" => "M8 3H21V18H8ZM3 7V22H17M12 7H17M12 11H17M12 15H15",
            "float" or "shelf" => "M3 5H21V20H3ZM3 14H8L10 17H14L16 14H21M8 5V10H16V5",
            "copy" => "M8 3H21V16H8ZM3 8V21H16",
            "copyPath" => "M9 8L12 5A4 4 0 0 1 18 11L15 14M15 10L12 13A4 4 0 0 1 6 7L9 4M8 16L5 19M10 18L7 21",
            "terminal" => "M3 4H21V20H3ZM7 9L10 12L7 15M13 15H17",
            "folder" or "explorer" => "M3 6H10L12 9H22L19 20H3ZM3 6V3H10L12 6H20V9",
            "open" => "M14 3H21V10M21 3L10 14M10 4H4V21H20V14",
            "delete" => "M5 7H19M9 7V3H15V7M7 7L8 21H16L17 7M10 10V17M14 10V17",
            "plus" => "M12 4V20M4 12H20",
            "activity" => "M4 7A9 9 0 1 1 3 14M4 3V8H9M12 7V12L16 14",
            _ => "M5 3H14L20 9V21H5ZM14 3V9H20M9 13H16M9 17H14"
        };
        if (!Cache.TryGetValue(data, out var geometry)) { geometry = Geometry.Parse(data); geometry.Freeze(); Cache[data] = geometry; }
        double size = Math.Min(ActualWidth, ActualHeight);
        dc.PushTransform(new TranslateTransform((ActualWidth-size)/2, (ActualHeight-size)/2));
        dc.PushTransform(new ScaleTransform(size/24, size/24));
        dc.DrawGeometry(null, new Pen(Stroke, 1.65) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, geometry);
        dc.Pop(); dc.Pop();
    }
}
