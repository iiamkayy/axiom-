using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace AxiomOptimizer;

// A hue ring you click or drag. Degrees run clockwise from red at the right.
public class ColorWheel : FrameworkElement
{
    public static readonly DependencyProperty AngleProperty = DependencyProperty.Register(nameof(Angle), typeof(int), typeof(ColorWheel),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));
    public int Angle { get => (int)GetValue(AngleProperty); set => SetValue(AngleProperty, value); }
    public bool Signed { get; set; }

    static Color Hue(double h)
    {
        byte F(double n) { var k = (n + (h + 360) % 360 / 60) % 6; return (byte)(255 * (1 - Math.Clamp(Math.Min(k, 4 - k), 0, 1))); }
        return Color.FromRgb(F(5), F(3), F(1));
    }

    protected override void OnRender(DrawingContext dc)
    {
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        var r = Math.Min(c.X, c.Y) - 10;
        Point At(double a) => new(c.X + r * Math.Cos(a * Math.PI / 180), c.Y + r * Math.Sin(a * Math.PI / 180));
        dc.DrawEllipse(Brushes.Transparent, null, c, r + 10, r + 10);
        for (var a = 0; a < 360; a += 3) dc.DrawLine(new Pen(new SolidColorBrush(Hue(a)), 14), At(a), At(a + 4));
        dc.DrawEllipse(new SolidColorBrush(Hue(Angle)), new Pen(Brushes.White, 3), At(Angle), 9, 9);
        dc.DrawEllipse(new SolidColorBrush(Hue(Angle)), null, c, r / 3, r / 3);
    }

    void Pick(Point p)
    {
        var a = (int)Math.Round(Math.Atan2(p.Y - ActualHeight / 2, p.X - ActualWidth / 2) * 180 / Math.PI);
        Angle = Signed ? a : (a + 360) % 360;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { CaptureMouse(); Pick(e.GetPosition(this)); }
    protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) Pick(e.GetPosition(this)); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();
}
