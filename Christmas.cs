using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace AxiomOptimizer;

public class Lights : Canvas
{
    public Lights()
    {
        Height = 12; IsHitTestVisible = false; ClipToBounds = true;
        SizeChanged += (_, _) =>
        {
            Children.Clear();
            string[] colors = ["#FFC766", "#FFE2A8", "#FF5A5A", "#FFC766"];
            for (var i = 0; i * 34 < ActualWidth; i++)
            {
                var bulb = new Ellipse { Width = 7, Height = 9, Fill = (Brush)new BrushConverter().ConvertFromString(colors[i % 4])! };
                SetLeft(bulb, i * 34 + 10); SetTop(bulb, i % 2 * 3);
                Children.Add(bulb);
                var blink = new DoubleAnimation(1, 0.25, TimeSpan.FromSeconds(0.9)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(i % 4 * 0.45) };
                Timeline.SetDesiredFrameRate(blink, 20);
                bulb.BeginAnimation(OpacityProperty, blink);
            }
        };
    }
}

public partial class MainWindow
{
    void Festive()
    {
        // Rounded corners on Windows 10 and 11. Maximized windows stay square.
        void Round()
        {
            var r = WindowState == WindowState.Maximized ? 0 : 16;
            Root.Clip = new RectangleGeometry(new Rect(0, 0, Root.ActualWidth, Root.ActualHeight), r, r);
        }
        Root.SizeChanged += (_, _) => Round();
        Round();
    }
}

public class CountdownBox : Border
{
    public CountdownBox()
    {
        Loaded += (_, _) => Visibility = Prefs.Now.Countdown ? Visibility.Visible : Visibility.Collapsed;
        var time = new TextBlock { FontSize = 22, FontWeight = FontWeights.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = "Christmas Countdown", Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center });
        panel.Children.Add(time);
        panel.Children.Add(new TextBlock { Text = "days : hours : min : sec", FontSize = 10, Foreground = Brushes.Pink, HorizontalAlignment = HorizontalAlignment.Center });
        var frame = new Grid();
        frame.Children.Add(panel);
        frame.Children.Add(new Image { Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/xmas/holly.png")), Width = 34, Height = 34, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -16, -28, 0) });
        Child = frame;
        Padding = new Thickness(18, 5, 18, 5); CornerRadius = new CornerRadius(14); BorderThickness = new Thickness(2);
        BorderBrush = new SolidColorBrush(Color.FromRgb(255, 90, 106));
        Background = new SolidColorBrush(Color.FromArgb(220, 60, 8, 18));
        void Tick()
        {
            var now = DateTime.Now;
            var target = new DateTime(now.Year, 12, 25);
            if (now.Date > target) target = target.AddYears(1);
            var left = target - now;
            time.Text = left <= TimeSpan.Zero ? "Merry Christmas!" : $"{left.Days:00} : {left.Hours:00} : {left.Minutes:00} : {left.Seconds:00}";
        }
        Tick();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => Tick();
        timer.Start();
    }
}
