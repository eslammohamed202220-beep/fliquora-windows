using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Fliquora.Core.Converters;
using Fliquora.Desktop.UI;

namespace Fliquora.Desktop.Views;

internal sealed class PerspectiveWindow : Window
{
    public double[] Corners { get; private set; }
    private readonly Canvas _canvas = new() { Background = Brushes.Transparent, ClipToBounds = true };
    private readonly Image _image;
    private readonly Polygon _polygon = new() { StrokeThickness = 2, IsHitTestVisible = false };
    private readonly Ellipse[] _handles = new Ellipse[4];
    private int _drag = -1;
    private Rect _rect;
    private readonly TextBlock _error = WorkflowForms.Text("", 12);
    public PerspectiveWindow(byte[] bytes, double[]? corners)
    {
        Corners = corners?.ToArray() ?? new[] { .06, .06, .94, .06, .94, .94, .06, .94 };
        Title = "Fliquora — Document corners"; Width = 820; Height = 680; MinWidth = 600; MinHeight = 460; WindowStartupLocation = WindowStartupLocation.CenterOwner; WindowFinish.Attach(this);
        var root = new Grid { Margin = new Thickness(24) }; root.RowDefinitions.Add(new() { Height = GridLength.Auto }); root.RowDefinitions.Add(new()); root.RowDefinitions.Add(new() { Height = GridLength.Auto }); Content = root;
        root.Children.Add(WorkflowForms.Text("Drag the four corners onto your document. Applied proportionally to every selected page.", 17));
        Grid.SetRow(_canvas, 1); root.Children.Add(_canvas); _image = new() { Source = TargetSizeWindow.Bitmap(bytes), IsHitTestVisible = false }; _canvas.Children.Add(_image); _polygon.SetResourceReference(Shape.StrokeProperty, "AccentBrush"); _canvas.Children.Add(_polygon);
        for (int i = 0; i < 4; i++) { var dot = new Ellipse { Width = 18, Height = 18, StrokeThickness = 2, Cursor = Cursors.SizeAll }; dot.SetResourceReference(Shape.FillProperty, "AccentBrush"); dot.SetResourceReference(Shape.StrokeProperty, "SurfaceBrush"); _canvas.Children.Add(dot); _handles[i] = dot; int index = i; dot.MouseLeftButtonDown += (_, e) => { _drag = index; _canvas.CaptureMouse(); e.Handled = true; }; }
        _canvas.SizeChanged += (_, _) => Draw(); _canvas.MouseMove += (_, e) => { if (_drag < 0) return; Point p = e.GetPosition(_canvas); Corners[_drag * 2] = Math.Clamp((p.X - _rect.X) / _rect.Width, 0, 1); Corners[_drag * 2 + 1] = Math.Clamp((p.Y - _rect.Y) / _rect.Height, 0, 1); Draw(); };
        _canvas.MouseLeftButtonUp += (_, _) => { _drag = -1; _canvas.ReleaseMouseCapture(); };
        var footer = new DockPanel { Margin = new Thickness(0, 16, 0, 0) }; Grid.SetRow(footer, 2); root.Children.Add(footer);
        var use = WorkflowForms.Button("Use these corners", () => { try { DocumentPerspective.Validate(Corners); DialogResult = true; } catch (Exception ex) { _error.Text = ex.Message; } }, true); DockPanel.SetDock(use, Dock.Right); footer.Children.Add(use); footer.Children.Add(_error);
    }
    private void Draw()
    {
        double w = _image.Source.Width, h = _image.Source.Height, scale = Math.Min(Math.Max(1, _canvas.ActualWidth - 24) / w, Math.Max(1, _canvas.ActualHeight - 24) / h);
        _rect = new((_canvas.ActualWidth - w * scale) / 2, (_canvas.ActualHeight - h * scale) / 2, w * scale, h * scale);
        _image.Width = _rect.Width; _image.Height = _rect.Height; Canvas.SetLeft(_image, _rect.X); Canvas.SetTop(_image, _rect.Y); _polygon.Points.Clear();
        for (int i = 0; i < 4; i++) { double x = _rect.X + Corners[i * 2] * _rect.Width, y = _rect.Y + Corners[i * 2 + 1] * _rect.Height; _polygon.Points.Add(new(x, y)); Canvas.SetLeft(_handles[i], x - 9); Canvas.SetTop(_handles[i], y - 9); }
    }
}
