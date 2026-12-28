using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace AxiomOptimizer;

public class ProfileCard : Border
{
    public ProfileCard()
    {
        Margin = new Thickness(10, 4, 10, 8); Padding = new Thickness(10, 8, 6, 8); CornerRadius = new CornerRadius(14); BorderThickness = new Thickness(1);
        SetResourceReference(BackgroundProperty, "CardBg");
        SetResourceReference(BorderBrushProperty, "Edge");
        Loaded += (_, _) => Refresh();
    }

    public void Refresh()
    {
        var user = Account.Current;
        var row = new DockPanel();
        var gear = new Button { Content = "⚙", FontSize = 17, Padding = new Thickness(8, 2, 8, 2), ToolTip = "Settings" };
        gear.Click += (_, _) =>
        {
            var model = (MainViewModel)Application.Current.MainWindow.DataContext;
            model.Current = model.Pages.SourceCollection.Cast<PageViewModel>().First(p => p.Title == "Settings");
        };
        DockPanel.SetDock(gear, Dock.Right);
        row.Children.Add(gear);

        var face = new Grid { Width = 38, Height = 38, Margin = new Thickness(0, 0, 9, 0) };
        var circle = new Ellipse();
        circle.SetResourceReference(Shape.FillProperty, "Accent");
        face.Children.Add(circle);
        var path = user == null ? null : Account.AvatarPath(user.Email);
        if (path != null && File.Exists(path))
        {
            var picture = new BitmapImage();
            picture.BeginInit(); picture.CacheOption = BitmapCacheOption.OnLoad; picture.CreateOptions = BitmapCreateOptions.IgnoreImageCache; picture.UriSource = new Uri(path); picture.EndInit();
            circle.Fill = new ImageBrush(picture);
        }
        else face.Children.Add(new TextBlock { Text = user?.Username[..1].ToUpperInvariant() ?? "?", FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(face);

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = user?.Username ?? "Guest", FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        text.Children.Add(Tester.Active
            ? new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 0, 7, 1), HorizontalAlignment = HorizontalAlignment.Left, Background = new SolidColorBrush(Color.FromRgb(255, 196, 61)), Child = new TextBlock { Text = "★ TESTER", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = Brushes.Black } }
            : new TextBlock { Text = user == null ? "Not signed in" : "Member", FontSize = 11, Opacity = 0.7 });
        row.Children.Add(text);
        Child = row;
    }
}
