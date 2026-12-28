using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace AxiomOptimizer;

// A number that counts up or down to each new reading.
public class CountText : TextBlock
{
    public static readonly DependencyProperty NumberProperty = DependencyProperty.Register(nameof(Number), typeof(double), typeof(CountText), new PropertyMetadata(double.NaN, (d, _) => ((CountText)d).Move()));
    static readonly DependencyProperty ShownProperty = DependencyProperty.Register("Shown", typeof(double), typeof(CountText), new PropertyMetadata(double.NaN, (d, _) => ((CountText)d).Draw()));
    public static readonly DependencyProperty FormatProperty = DependencyProperty.Register(nameof(Format), typeof(string), typeof(CountText), new PropertyMetadata("0", (d, _) => ((CountText)d).Draw()));

    public double Number { get => (double)GetValue(NumberProperty); set => SetValue(NumberProperty, value); }
    public string Format { get => (string)GetValue(FormatProperty); set => SetValue(FormatProperty, value); }

    public CountText() => Text = "—";

    void Move()
    {
        var from = (double)GetValue(ShownProperty);
        if (double.IsNaN(from) || double.IsNaN(Number)) { BeginAnimation(ShownProperty, null); SetValue(ShownProperty, Number); return; }
        BeginAnimation(ShownProperty, new DoubleAnimation(from, Number, TimeSpan.FromMilliseconds(700)) { EasingFunction = new CubicEase() });
    }

    void Draw()
    {
        var value = (double)GetValue(ShownProperty);
        Text = double.IsNaN(value) ? "—" : value.ToString(Format);
    }
}
