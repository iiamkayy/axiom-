using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

using System.Diagnostics;
using Monitor = AxiomOptimizer.Monitor;

namespace AxiomOptimizer;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Theme.Apply(Prefs.Now.Theme);
    }
}

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainViewModel();
        void Pick()
        {
            if ((Results.SelectedItem ?? (Results.Items.Count > 0 ? Results.Items[0] : null)) is MainViewModel.Hit hit) ((MainViewModel)DataContext).Open(hit);
        }
        Results.PreviewMouseLeftButtonUp += (_, _) => { if (Results.SelectedItem != null) Pick(); };
        SearchBox.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) Pick();
            else if (e.Key == Key.Escape) SearchBox.Text = "";
            else if (e.Key == Key.Down) Results.SelectedIndex = Math.Min(Results.SelectedIndex + 1, Results.Items.Count - 1);
            else if (e.Key == Key.Up) Results.SelectedIndex = Math.Max(Results.SelectedIndex - 1, 0);
            else return;
            e.Handled = true;
        };
        PreviewKeyDown += (_, e) => { if (Gate.Visibility != Visibility.Visible && e.Key == Key.K && Keyboard.Modifiers == ModifierKeys.Control) { SearchBox.Focus(); e.Handled = true; } };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.F11 && Keyboard.Modifiers == ModifierKeys.None) Full_Click(this, e);
            else if (e.Key == Key.Escape && WindowState == WindowState.Maximized) WindowState = WindowState.Normal;
        };
    }

    private void Full_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        Root.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0.3, 1, TimeSpan.FromMilliseconds(300)));
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);
    private void Close_Click(object sender, RoutedEventArgs e) => SystemCommands.CloseWindow(this);
}

public class PageViewModel(string group, string title, string icon, string summary, int stage)
{
    public string Group { get; } = group;
    public string Title { get; } = title;
    public string Icon { get; } = icon;
    public string IconFile => $"pack://application:,,,/Assets/{Title.ToLowerInvariant().Replace(' ', '-')}.png";
    public string Summary { get; } = summary;
    public int Stage { get; } = stage;
    public MainViewModel Main { get; set; } = null!;
}
public class DashboardViewModel() : PageViewModel("Optimize", "Dashboard", "M3,3 H10 V10 H3 Z M14,3 H21 V10 H14 Z M3,14 H10 V21 H3 Z M14,14 H21 V21 H14 Z", "", 1);
public class CheckViewModel() : PageViewModel("Optimize", "PC check", "M12,4 A8,8 0 1 1 11.9,4 M12,2 V8 M12,16 V22 M2,12 H8 M16,12 H22", "", 2);
public class TweaksViewModel() : PageViewModel("Optimize", "Tweaks", "M3,17 A9,9 0 1 1 21,17 M12,15 L16,9", "", 3);

public class Stat(string label, string format) : INotifyPropertyChanged
{
    public string Label => label;
    public string Format => format;
    public double Number { get; private set; } = double.NaN;
    public string Note { get; private set; } = "";
    public void Set(double? number, string note)
    {
        Number = number ?? double.NaN; Note = note;
        PropertyChanged?.Invoke(this, new(""));
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}
public record Row(Tweak Tweak, bool IsOn);

public class Command(Action<object?> run) : ICommand
{
    public event EventHandler? CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object? p) => true;
    public void Execute(object? p)
    {
        try { run(p); } catch (Exception e) { MessageBox.Show(e.Message, "AXIOM"); }
    }
}

public partial class MainViewModel : INotifyPropertyChanged
{
    private PageViewModel _current;
    private readonly Monitor _monitor = new();
    private readonly List<(double Cpu, double? Gpu)> _samples = new();
    private bool _busy;

    public MainViewModel()
    {
        var display = new DisplayViewModel();
        PageViewModel[] pages =
        [
            display, new ResolutionViewModel(), new CrosshairViewModel(), new DashboardViewModel(), new CheckViewModel(), new TweaksViewModel(),
            new CleanerViewModel(),
            new StartupViewModel(),
            new ServicesViewModel(),
            new RamViewModel(),
            new FpsViewModel(),
            new PresetsViewModel(), new RaidViewModel(), new SettingsViewModel(),
        ];
        foreach (var page in pages) page.Main = this;
        _current = pages[0];
        Pages = new ListCollectionView(pages);
        Pages.GroupDescriptions.Add(new PropertyGroupDescription(nameof(PageViewModel.Group)));

        Toggle = new(p => { var r = (Row)p!; if (r.IsOn) r.Tweak.Undo(); else r.Tweak.Apply(); Refresh(); });
        AllOn = new(p => { foreach (var t in Tweak.All) if (t.Category == (string)p! && !t.IsOn) t.Apply(); Refresh(); });
        Best = new(_ => { foreach (var t in Tweak.All) if (!t.IsOn) t.Apply(); Refresh(); });
        UndoAll = new(_ => { foreach (var t in Tweak.All) t.Undo(); RestorePlan(); Refresh(); });
        FixHz = new(_ => { Checks.SetHz(false); Scan.Execute(null); });
        UndoHz = new(_ => { Checks.SetHz(true); Scan.Execute(null); });
        Scan = new(async _ => { Results = await Task.Run(Checks.Run); Refresh(); });

        Application.Current.Exit += (_, _) => { foreach (var id in _lowered) try { Process.GetProcessById(id).PriorityClass = ProcessPriorityClass.Normal; } catch { } };
        Refresh();
        Scan.Execute(null);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += async (_, _) => { if (Store.Originals.ContainsKey("focus")) SetPriority(ProcessPriorityClass.High); CalmTick(); await Tick(); };
        timer.Start();
    }

    public ListCollectionView Pages { get; }
    public record Hit(string Title, string Where, PageViewModel Page, Action? Run = null);
    string _search = "";
    public string Search
    {
        get => _search;
        set { _search = value; Notify(); Notify(nameof(Hits)); Notify(nameof(HasHits)); }
    }
    public bool HasHits => Hits.Length > 0;
    public Hit[] Hits => _search.Trim().Length == 0 ? [] : Index()
        .Where(h => _search.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => (h.Title + " " + h.Where).Contains(w, StringComparison.OrdinalIgnoreCase)))
        .Take(10).ToArray();

    IEnumerable<Hit> Index()
    {
        var pages = Pages.SourceCollection.Cast<PageViewModel>().ToList();
        PageViewModel Page(string title) => pages.First(p => p.Title == title);
        foreach (var p in pages) yield return new(p.Title, "Page", p);
        var display = (DisplayViewModel)Page("Display");
        foreach (var k in "Hue,Saturation,Temperature,Red,Green,Blue,Brightness,Contrast,Gamma,Vibrance,Darken a colour".Split(','))
            yield return new(k, "Display setting", display);
        foreach (var c in display.Cards) yield return new(c.Name, "Color preset", display, () => display.Preset.Execute(c.Name));
        var cross = (CrosshairViewModel)Page("Crosshair");
        foreach (var c in cross.Presets) yield return new(c.Name, "Crosshair preset", cross, () => cross.Code = c.Code);
        foreach (var t in Tweak.All) yield return new(t.Name, "Tweak, " + t.Category, Page("Tweaks"), () => Tweaks!.Filter = r => ((Row)r).Tweak.Name == t.Name);
        foreach (var s in ((ServicesViewModel)Page("Services")).Items) yield return new(s.Title, "Service", Page("Services"));
        yield return new("Boost game", "Dashboard", Page("Dashboard"));
        yield return new("Refresh rate Hz", "PC check", Page("PC check"));
        yield return new("Temp files", "Cleaner", Page("Cleaner"));
    }

    public void Open(Hit hit)
    {
        if (Tweaks != null) Tweaks.Filter = null;
        Current = hit.Page;
        hit.Run?.Invoke();
        Search = "";
    }
    public Command Toggle { get; }
    public Command AllOn { get; }
    public Command Best { get; }
    public Command UndoAll { get; }
    public Command Scan { get; }
    public Command FixHz { get; }
    public Command UndoHz { get; }
    public Stat[] Stats { get; } =
    [
        new("CPU", "0'%'"), new("GPU", "0'%'"), new("RAM", "0.0' GB'"), new("Free on C:", "0' GB'"),
    ];
    public PointCollection CpuLine { get; private set; } = new();
    public PointCollection GpuLine { get; private set; } = new();
    public Check[] Results { get; private set; } = [];
    public ListCollectionView? Tweaks { get; private set; }
    public string History => Store.History;
    public string Issues => Results.Length == 0 ? "Checking…" : string.Join("\n",
        Results.Where(r => r.Status is "Warning" or "Needs Attention").Select(r => $"{r.Name}: {r.Status}").DefaultIfEmpty("No problems found by the checks that could run."));
    public string Summary => $"{Tweak.All.Count(t => t.IsOn)} of {Tweak.All.Length} tweaks on";

    private void Refresh()
    {
        PowerPlan.Forget();
        Tweaks = new ListCollectionView(Tweak.All.Select(t => new Row(t, t.IsOn)).ToList());
        Tweaks.GroupDescriptions.Add(new PropertyGroupDescription("Tweak.Category"));
        Notify("");
    }

    private async Task Tick()
    {
        if (_busy) return;
        _busy = true;
        Game = await Task.Run(Detect);
        Notify(nameof(GameText));
        var errors = new List<string>();
        T? Try<T>(string name, Func<T> read)
        {
            try { return read(); } catch (Exception e) { errors.Add($"{name}: {e.Message}"); return default; }
        }
        try
        {
            var (cpu, gpu, ram, free, top) = await Task.Run(() => (
                Try<double?>("CPU", () => _monitor.Cpu()), _monitor.Gpu(),
                Try<Native.Memory?>("RAM", () => Monitor.Ram()),
                Try<double?>("Storage", () => new System.IO.DriveInfo("C").AvailableFreeSpace / 1073741824.0),
                Try("Processes", ReadTopRam)));
            _samples.Add((cpu ?? 0, gpu));
            if (_samples.Count > 60) _samples.RemoveAt(0);
            Stats[0].Set(cpu, $"{Environment.ProcessorCount} threads");
            Stats[1].Set(gpu, gpu is null ? "Waiting or not available" : "Busiest engine");
            Stats[2].Set(ram is { } m ? (m.Total - m.Avail) / 1073741824.0 : null, ram is { } n ? $"of {n.Total / 1073741824.0:F0} GB, {n.Load}%" : "Not available");
            Stats[3].Set(free, "Available storage");
            var start = 60 - _samples.Count;
            CpuLine = new(_samples.Select((v, i) => new Point((start + i) * 10, 150 - v.Cpu * 1.5)));
            GpuLine = new(_samples.Select((v, i) => (v.Gpu, i)).Where(v => v.Gpu != null).Select(v => new Point((start + v.i) * 10, 150 - v.Gpu!.Value * 1.5)));
            TopRam = top ?? "Not available";
            MonitorStatus = errors.Count == 0 ? $"Last reading {DateTime.Now:T}" : string.Join("; ", errors);
        }
        catch (Exception e) { MonitorStatus = "Monitoring error: " + e.Message; }
        finally
        {
            foreach (var p in new[] { nameof(CpuLine), nameof(GpuLine), nameof(TopRam), nameof(MonitorStatus) }) Notify(p);
            _busy = false;
        }
    }

    public PageViewModel Current
    {
        get => _current;
        set { if (value is not null && value != _current) { if (Tweaks != null) Tweaks.Filter = null; _current = value; Notify(); } }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Notify([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
