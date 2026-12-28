using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using Microsoft.Win32;

namespace AxiomOptimizer;

static class GameFinder
{
    public static string? Find(string game)
    {
        if (game == "Roblox")
        {
            var versions = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "Versions");
            return !Directory.Exists(versions) ? null : Directory.GetDirectories(versions)
                .Select(d => Path.Combine(d, "RobloxPlayerBeta.exe")).Where(File.Exists).OrderByDescending(File.GetLastWriteTime).FirstOrDefault();
        }
        var exe = game switch { "Rust" => "RustClient.exe", "ROB RUN" => "ROB RUN.exe", _ => null };
        var steam = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")?.GetValue("SteamPath") as string;
        if (exe == null || steam == null) return null;
        var list = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        var libraries = File.Exists(list)
            ? Regex.Matches(File.ReadAllText(list), "\"path\"\\s+\"([^\"]+)\"").Select(m => m.Groups[1].Value.Replace(@"\\", @"\")) : [];
        foreach (var library in libraries.Append(steam))
        {
            var common = Path.Combine(library, "steamapps", "common");
            if (!Directory.Exists(common)) continue;
            foreach (var dir in Directory.GetDirectories(common))
                if (File.Exists(Path.Combine(dir, exe))) return Path.Combine(dir, exe);
        }
        return null;
    }
}

public record Res(uint W, uint H, string Label);

public class ResolutionViewModel : PageViewModel
{
    Native.DevMode? _previous;
    public ResolutionViewModel() : base("Look", "Resolution", "M3,4 H21 V17 H3 Z M8,21 H16 M7,13 L11,9 M17,8 L13,12", "", 0) =>
        Application.Current.Exit += (_, _) => Restore();

    public Res[] Presets { get; } =
    [
        new(1440, 1080, "4:3 stretched, sharpest"), new(1280, 960, "4:3 stretched, classic"),
        new(1024, 768, "4:3 stretched, lowest"), new(1280, 1024, "5:4 stretched"), new(1680, 1050, "16:10, mild stretch"),
    ];

    static Native.DevMode Current()
    {
        var d = new Native.DevMode { Size = 220 };
        Native.EnumDisplaySettings(null, -1, ref d);
        return d;
    }

    static bool Set(Native.DevMode d)
    {
        d.Fields = 0x40000 | 0x80000 | 0x100000 | 0x400000;
        // 4: temporary change, not written to the registry.
        return Native.ChangeDisplaySettingsEx(null, ref d, 0, 2, 0) == 0 && Native.ChangeDisplaySettingsEx(null, ref d, 0, 4, 0) == 0;
    }

    void Restore() { if (_previous is { } old && Set(old)) _previous = null; }

    public Command Reset => new(_ => Restore());

    public Command Apply => new(p =>
    {
        var res = (Res)p!;
        var now = Current();
        Native.DevMode? best = null;
        for (var n = 0; ; n++)
        {
            var d = new Native.DevMode { Size = 220 };
            if (!Native.EnumDisplaySettings(null, n, ref d)) break;
            if (d.Width == res.W && d.Height == res.H && d.Bpp == now.Bpp && (best == null || d.Hz > best.Value.Hz)) best = d;
        }
        if (best == null) { MessageBox.Show($"Your driver does not list {res.W}×{res.H}. Create it as a custom resolution in your GPU control panel first.", "AXIOM"); return; }
        _previous ??= now;
        if (!Set(best.Value)) { MessageBox.Show("Windows rejected that mode.", "AXIOM"); return; }
        // Reverts unless confirmed within 15 seconds.
        var window = new Window { Title = "Keep this resolution?", Width = 320, Height = 120, Topmost = true, WindowStartupLocation = WindowStartupLocation.CenterScreen };
        var keep = new System.Windows.Controls.Button { Content = "Keep (reverts in 15 seconds)", Margin = new Thickness(20) };
        keep.Click += (_, _) => window.DialogResult = true;
        window.Content = keep;
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        timer.Tick += (_, _) => window.Close();
        timer.Start();
        var kept = window.ShowDialog() == true;
        timer.Stop();
        if (!kept) Restore();
    });
}
