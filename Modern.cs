using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace AxiomOptimizer;

public class Snow : Canvas
{
    public Snow() { IsHitTestVisible = false; ClipToBounds = true; Loaded += (_, _) => Start(); SizeChanged += (_, _) => { if (Children.Count > 0) Start(); }; }

    public void Stop() => Children.Clear();

    public void Start()
    {
        Children.Clear();
        var r = new Random(7);
        for (var i = 0; i < 70; i++)
        {
            var size = 1.5 + r.NextDouble() * 3.5;
            var move = new TranslateTransform();
            var flake = new Ellipse { Width = size, Height = size, Fill = Brushes.White, Opacity = 0.15 + r.NextDouble() * 0.45, RenderTransform = move };
            SetLeft(flake, r.NextDouble() * ActualWidth);
            Children.Add(flake);
            var seconds = 9 + r.NextDouble() * 14;
            var fall = new DoubleAnimation(-10, ActualHeight + 10, TimeSpan.FromSeconds(seconds)) { RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(-r.NextDouble() * seconds) };
            var sway = new DoubleAnimation(-14, 14, TimeSpan.FromSeconds(2 + r.NextDouble() * 3)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
            Timeline.SetDesiredFrameRate(fall, 30);
            Timeline.SetDesiredFrameRate(sway, 30);
            move.BeginAnimation(TranslateTransform.YProperty, fall);
            move.BeginAnimation(TranslateTransform.XProperty, sway);
        }
    }
}

public record StartupItem(string Name, string Publisher, bool On, bool Locked)
{
    public string Info => $"{Publisher} · Current user startup" + (Locked ? " · Protected: security, driver or input software" : "");
    public string Action => Locked ? "Protected" : On ? "On" : "Off";
}

public class StartupViewModel : PageViewModel, INotifyPropertyChanged
{
    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static readonly string[] Keep = ["security", "defender", "antivirus", "logi", "razer", "corsair", "steelseries", "synapse", "realtek", "nvidia", "amd", "intel", "synaptics", "elan", "wacom", "axiom"];

    public StartupViewModel() : base("System", "Startup apps", "M11,3 L13,10 L20,12 L13,14 L11,21 L9,14 L2,12 L9,10 Z", "", 5) => Load();

    public List<StartupItem> Items { get; private set; } = new();

    static StartupItem Item(string name, string command, bool on)
    {
        var publisher = "Unknown publisher";
        try
        {
            var text = Environment.ExpandEnvironmentVariables(command).Trim();
            var path = text.StartsWith('"') ? text.Split('"')[1] : text[..(text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase) + 4)];
            if (FileVersionInfo.GetVersionInfo(path).CompanyName is { Length: > 0 } company) publisher = company;
        }
        catch { }
        var all = $"{name} {command} {publisher}";
        return new(name, publisher, on, Keep.Any(k => all.Contains(k, StringComparison.OrdinalIgnoreCase)));
    }

    void Load()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Run);
        var on = (key?.GetValueNames() ?? []).Select(n => Item(n, key!.GetValue(n)?.ToString() ?? "", true));
        var off = Store.Originals.Where(o => o.Key.StartsWith("run|")).Select(o => Item(o.Key[4..], o.Value![2..], false));
        Items = on.Concat(off.ToList()).OrderBy(i => i.Name).ToList();
        PropertyChanged?.Invoke(this, new(""));
    }

    static void Set(StartupItem item, bool enable)
    {
        using var key = Registry.CurrentUser.CreateSubKey(Run);
        var id = "run|" + item.Name;
        if (enable)
        {
            if (Store.Originals.GetValueOrDefault(id) is not { } saved) return;
            key.SetValue(item.Name, saved[2..], saved[0] == 'e' ? RegistryValueKind.ExpandString : RegistryValueKind.String);
            Store.Originals.Remove(id);
        }
        else
        {
            if (item.Locked || key.GetValue(item.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not string value) return;
            Store.Originals[id] = (key.GetValueKind(item.Name) == RegistryValueKind.ExpandString ? "e:" : "s:") + value;
            Store.Save();
            key.DeleteValue(item.Name);
        }
        Store.Save();
        Store.Log($"Startup app {item.Name}: {(enable ? "restored" : "turned off")}");
    }

    public Command Toggle => new(p => { var i = (StartupItem)p!; Set(i, !i.On); Load(); });
    public Command AllOff => new(_ => { foreach (var i in Items.Where(i => i.On && !i.Locked)) Set(i, false); Load(); });
    public Command RestoreAll => new(_ => { foreach (var i in Items.Where(i => !i.On)) Set(i, true); Load(); });
    public event PropertyChangedEventHandler? PropertyChanged;
}

public partial class MainWindow
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    void Modern_Loaded(object sender, RoutedEventArgs e)
    {
        using (var key = Registry.CurrentUser.OpenSubKey(RunKey)) AutoStart.IsChecked = key?.GetValue("AxiomOptimizer") != null;
        Festive();
        SnowOn.IsChecked = Prefs.Now.Snow;
        Flakes.Loaded += (_, _) => { if (!Prefs.Now.Snow) Flakes.Stop(); };
        ApplyPrefs();
        if (Prefs.Now.Fullscreen) WindowState = WindowState.Maximized;
        var model = (MainViewModel)DataContext;
        if (model.Pages.SourceCollection.Cast<PageViewModel>().FirstOrDefault(p => p.Title == Prefs.Now.StartPage) is { } first) model.Current = first;
        // Snow pauses while you are in a game.
        Deactivated += (_, _) => Flakes.Stop();
        Activated += (_, _) => { if (SnowOn.IsChecked == true) Flakes.Start(); };
        ((MainViewModel)DataContext).PropertyChanged += (_, a) =>
        {
            if (a.PropertyName != "Current") return;
            var slide = new TranslateTransform();
            PageHost.RenderTransform = slide;
            var ease = new CubicEase();
            PageHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(320)) { EasingFunction = ease });
            slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(24, 0, TimeSpan.FromMilliseconds(380)) { EasingFunction = ease });
        };
    }

    public void ApplyPrefs()
    {
        var p = Prefs.Now;
        Theme.Apply(p.Theme);
        var own = System.IO.File.Exists(p.Background);
        var art = new System.Windows.Media.Imaging.BitmapImage();
        try
        {
            art.BeginInit();
            art.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            art.CreateOptions = System.Windows.Media.Imaging.BitmapCreateOptions.IgnoreImageCache;
            art.UriSource = new Uri(own ? p.Background : "pack://application:,,,/Assets/bg.png");
            art.EndInit();
            BgArt.Source = art;
        }
        catch (Exception x) { Store.Log("Background could not be loaded: " + x.Message); own = false; }
        BgArt.Visibility = own || p.Theme == "Christmas Red" ? Visibility.Visible : Visibility.Collapsed;
        PageHost.LayoutTransform = new ScaleTransform(p.UiScale / 100.0, p.UiScale / 100.0);
        LightArt.Visibility = p.Lights ? Visibility.Visible : Visibility.Collapsed;
        TreeArt.Visibility = GiftArt.Visibility = p.Decorations ? Visibility.Visible : Visibility.Collapsed;
        Topmost = p.OnTop;
    }

    void Discord_Click(object sender, RoutedEventArgs e) => Community.Open();

    void AutoStart_Click(object sender, RoutedEventArgs e)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (AutoStart.IsChecked == true) key.SetValue("AxiomOptimizer", $"\"{Environment.ProcessPath}\"");
        else key.DeleteValue("AxiomOptimizer", false);
    }

    void Snow_Click(object sender, RoutedEventArgs e) { if (SnowOn.IsChecked == true) Flakes.Start(); else Flakes.Stop(); }
}
