using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Controls.Primitives;

namespace AxiomOptimizer;

public static class Community
{
    public const string Discord = "https://discord.gg/ZKRkZKeJNV";
    public static void Open() => Process.Start(new ProcessStartInfo(Discord) { UseShellExecute = true });
}

public record Shared(string Theme, string Layout, int UiScale, bool Snow, bool Lights, bool Decorations, bool Countdown,
    bool OnTop, bool Fullscreen, string StartPage, Dictionary<string, int> Display, string Crosshair, string[] Tweaks);

public class PresetsViewModel : PageViewModel, INotifyPropertyChanged
{
    static readonly string FilePath = Path.Combine(Prefs.Dir, "presets.json");
    Dictionary<string, string> _saved = new();
    public PresetsViewModel() : base("App", "Presets", "", "", 0)
    {
        try { _saved = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(FilePath)) ?? new(); } catch { }
    }

    public string Name { get; set; } = "My setup";
    public string Code { get; set; } = "";
    public string Status { get; private set; } = "Save your setup, then send the code to a friend.";
    public string[] Saved => _saved.Keys.ToArray();
    public string? Selected { get => null; set { if (value != null && _saved.TryGetValue(value, out var c)) { Code = c; Say($"Loaded the code for “{value}”. Press Import to use it."); } } }

    T Page<T>() => Main.Pages.SourceCollection.OfType<T>().First();
    void Say(string text) { Status = text; PropertyChanged?.Invoke(this, new("")); }

    string Export()
    {
        var p = Prefs.Now;
        var data = new Shared(p.Theme, p.Layout, p.UiScale, p.Snow, p.Lights, p.Decorations, p.Countdown, p.OnTop, p.Fullscreen, p.StartPage,
            Page<DisplayViewModel>().Knobs.ToDictionary(k => k.Name, k => k.Value), Page<CrosshairViewModel>().Code,
            Tweak.All.Where(t => t.IsOn).Select(t => t.Name).ToArray());
        var bytes = new MemoryStream();
        using (var zip = new DeflateStream(bytes, CompressionLevel.SmallestSize)) zip.Write(JsonSerializer.SerializeToUtf8Bytes(data));
        return "AXIOM1-" + Convert.ToBase64String(bytes.ToArray()).Replace('+', '-').Replace('/', '_').TrimEnd('=');
    }

    static Shared Read(string code)
    {
        code = code.Trim();
        if (!code.StartsWith("AXIOM1-") || code.Length > 20000) throw new FormatException("Not an AXIOM preset code.");
        var text = code[7..].Replace('-', '+').Replace('_', '/');
        using var zip = new DeflateStream(new MemoryStream(Convert.FromBase64String(text.PadRight((text.Length + 3) / 4 * 4, '='))), CompressionMode.Decompress);
        // A fixed buffer stops a crafted code from expanding without limit.
        var buffer = new byte[100_000];
        var length = zip.ReadAtLeast(buffer, buffer.Length, false);
        return JsonSerializer.Deserialize<Shared>(buffer.AsSpan(0, length))!;
    }

    public Command Save => new(_ =>
    {
        Code = Export();
        _saved[Name.Trim().Length == 0 ? "My setup" : Name.Trim()] = Code;
        Directory.CreateDirectory(Prefs.Dir);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(_saved));
        Clipboard.SetText(Code);
        Say("Saved and copied. Send the code to anyone with AXIOM.");
    });

    public Command Import => new(_ =>
    {
        var s = Read(Code);
        var p = Prefs.Now;
        if (Theme.All.ContainsKey(s.Theme)) p.Theme = s.Theme;
        if (s.Layout is "Left" or "Right" or "Below") p.Layout = s.Layout;
        if (s.UiScale is 90 or 100 or 110) p.UiScale = s.UiScale;
        (p.Snow, p.Lights, p.Decorations, p.Countdown, p.OnTop, p.Fullscreen, p.StartPage) = (s.Snow, s.Lights, s.Decorations, s.Countdown, s.OnTop, s.Fullscreen, s.StartPage);
        p.Save();
        var window = (MainWindow)Application.Current.MainWindow;
        window.ApplyPrefs();
        window.SnowOn.IsChecked = p.Snow;
        window.SnowOn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        foreach (var k in Page<DisplayViewModel>().Knobs)
            if (s.Display.TryGetValue(k.Name, out var v)) k.Value = Math.Clamp(v, k.Min, k.Max);
        Page<CrosshairViewModel>().Code = s.Crosshair;
        // Only tweaks AXIOM knows, and only after asking.
        var tweaks = Tweak.All.Where(t => s.Tweaks.Contains(t.Name) && !t.IsOn).ToList();
        if (tweaks.Count > 0 && MessageBox.Show($"This preset also turns on {tweaks.Count} Windows tweaks:\n\n{string.Join("\n", tweaks.Take(25).Select(t => t.Name))}{(tweaks.Count > 25 ? "\n…and more" : "")}\n\nApply them? Undo all reverses them.", "AXIOM", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
            foreach (var t in tweaks) t.Apply();
        Say("Preset imported.");
    });

    public Command Join => new(_ => Community.Open());
    public event PropertyChangedEventHandler? PropertyChanged;
}

public partial class MainViewModel
{
    static readonly string[] Heavy = ["chrome", "msedge", "firefox", "opera", "brave", "Spotify"];
    readonly HashSet<int> _lowered = new();
    public bool Calm
    {
        get => Store.Originals.ContainsKey("calm");
        set
        {
            if (value) Store.Originals["calm"] = "1"; else Store.Originals.Remove("calm");
            Store.Save();
            CalmTick();
        }
    }

    // Lowers background apps only while a game runs, and restores only what it lowered.
    void CalmTick()
    {
        var on = Calm && KnownGames.Any(g => Process.GetProcessesByName(g.Process).Length > 0);
        foreach (var name in Heavy.Concat(["OneDrive", "EpicGamesLauncher", "steamwebhelper"]))
            foreach (var p in Process.GetProcessesByName(name))
                try
                {
                    if (on && p.PriorityClass == ProcessPriorityClass.Normal) { p.PriorityClass = ProcessPriorityClass.BelowNormal; _lowered.Add(p.Id); }
                    else if (!on && _lowered.Remove(p.Id)) p.PriorityClass = ProcessPriorityClass.Normal;
                }
                catch { }
    }

    public Command CloseHeavy => new(_ =>
    {
        var open = Heavy.SelectMany(n => Process.GetProcessesByName(n)).Where(p => p.MainWindowHandle != IntPtr.Zero).ToList();
        if (open.Count == 0) { FocusStatus = "No browsers or Spotify windows are open."; Refresh(); return; }
        var names = string.Join(", ", open.Select(p => p.ProcessName).Distinct());
        if (MessageBox.Show($"Close {names}? Save anything you are working on first.", "AXIOM", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        FocusStatus = $"Asked {open.Count(p => p.CloseMainWindow())} window(s) to close.";
        Refresh();
    });
}
