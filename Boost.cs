using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace AxiomOptimizer;

public class RamViewModel() : PageViewModel("System", "RAM monitor", "M8,11 A4,4 0 1 1 8.1,11 M2,21 C3,13 13,13 14,21 M16,4 C21,4 21,11 16,11 M17,14 C20,15 22,17 22,21", "", 5);
public class CleanerViewModel() : PageViewModel("Optimize", "Cleaner", "M4,6 H20 M9,6 V3 H15 V6 M6,6 L7,21 H17 L18,6", "", 5);

public partial class MainViewModel
{
    // Only these processes count as games.
    public static readonly (string Process, string Name)[] KnownGames =
    [
        ("RobloxPlayerBeta", "Roblox"), ("ROB RUN", "ROB RUN"), ("RustClient", "Rust"), ("cs2", "Counter-Strike 2"),
        ("FortniteClient-Win64-Shipping", "Fortnite"), ("VALORANT-Win64-Shipping", "Valorant"), ("r5apex", "Apex Legends"),
        ("r5apex_dx12", "Apex Legends"), ("GTA5", "GTA V"), ("GTA5_Enhanced", "GTA V"), ("Overwatch", "Overwatch"),
        ("TslGame", "PUBG"), ("RocketLeague", "Rocket League"), ("dota2", "Dota 2"), ("League of Legends", "League of Legends"),
        ("Minecraft.Windows", "Minecraft"),
    ];
    public string Game { get; private set; } = "";
    public string GameText => Game == "" ? "No game detected. Start a game." : "Detected: " + Game;

    static string Detect()
    {
        var running = Process.GetProcesses().Select(p => p.ProcessName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return KnownGames.FirstOrDefault(g => running.Contains(g.Process)).Name ?? "";
    }

    public string BoostReport { get; private set; } = "Boost changes Windows gaming, recording and input settings, the power plan and this game's GPU preference.";
    public string CleanReport { get; private set; } = "Scan first. Only temp files older than one day are counted.";
    public string TopRam { get; private set; } = "Reading…";
    public string MonitorStatus { get; private set; } = "Starting monitoring…";

    const string High = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
    static string PowerCfg(string args)
    {
        using var p = Process.Start(new ProcessStartInfo("powercfg", args) { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true })!;
        var text = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return text;
    }
    static string ActivePlan() => System.Text.RegularExpressions.Regex.Match(PowerCfg("/getactivescheme"), "[0-9a-f-]{36}").Value;

    static Tweak GpuPreference(string exe) => new("Game", Path.GetFileName(exe) + " GPU preference", "",
        new Reg(@"Software\Microsoft\DirectX\UserGpuPreferences", exe, "GpuPreference=2;"));

    string? FindGame()
    {
        Game = Detect();
        foreach (var known in KnownGames.Where(g => g.Name == Game))
            foreach (var p in Process.GetProcessesByName(known.Process))
                try { if (p.MainModule?.FileName is { } path) return path; }
                // Anti-cheat can hide the path: fall back to the installed file.
                catch { if (GameFinder.Find(Game) is { } installed) return installed; }
        BoostReport = Game == "" ? "Nothing was changed. No game is running." : $"Nothing was changed. Windows would not share where {Game} is installed.";
        Refresh();
        return null;
    }

    static List<string> Boosted => (Store.Originals.GetValueOrDefault("boost") ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries).ToList();

    public Command BoostGame => new(_ =>
    {
        var exe = FindGame();
        if (exe == null) return;
        var done = Boosted;
        var lines = new List<string>();
        var tweaks = Tweak.All.Where(t => t.Category is "Gaming" or "Recording" or "Input").Append(GpuPreference(exe));
        foreach (var t in tweaks)
        {
            if (t.IsOn) { lines.Add($"{t.Name}: already set"); continue; }
            done.Add(t.Category == "Game" ? "exe:" + exe : t.Name);
            Store.Originals["boost"] = string.Join('\n', done.Distinct());
            try { t.Apply(); lines.Add($"{t.Name}: {(t.IsOn ? "applied" : "FAILED")}"); }
            catch (Exception e) { lines.Add($"{t.Name}: FAILED, {e.Message}"); }
        }
        var old = ActivePlan();
        if (old == High) lines.Add("High performance plan: already set");
        else if (old != "")
        {
            Store.Originals.TryAdd("plan", old);
            Store.Save();
            PowerCfg("/setactive " + High);
            lines.Add("High performance plan: " + (ActivePlan() == High ? "applied" : "FAILED or not available on this PC"));
        }
        lines.Add("NVIDIA driver profile: not applied (not built yet)");
        Store.Log($"Boost for {Game}");
        BoostReport = string.Join("\n", lines);
        Refresh();
    });

    public Command UndoBoost => new(_ =>
    {
        foreach (var item in Boosted)
        {
            if (item.StartsWith("exe:")) GpuPreference(item[4..]).Undo();
            else Tweak.All.FirstOrDefault(t => t.Name == item)?.Undo();
        }
        Store.Originals.Remove("boost");
        var planOk = true;
        if (Store.Originals.GetValueOrDefault("plan") is { } plan)
        {
            PowerCfg("/setactive " + plan);
            if (planOk = ActivePlan() == plan) Store.Originals.Remove("plan");
        }
        Store.Save();
        BoostReport = planOk ? "Boost changes restored." : "Settings restored, but the old power plan could not be set.";
        Refresh();
    });

    static List<FileInfo> TempFiles() => new DirectoryInfo(Path.GetTempPath())
        .EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint })
        .Where(f => f.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-1) && f.CreationTimeUtc < DateTime.UtcNow.AddDays(-1)).ToList();

    public Command ScanTemp => new(_ =>
    {
        var files = TempFiles();
        CleanReport = $"{files.Count} files, {files.Sum(f => f.Length) / 1048576.0:F0} MB in {Path.GetTempPath()}";
        Notify(nameof(CleanReport));
    });

    public Command CleanTemp => new(_ =>
    {
        if (MessageBox.Show($"Permanently delete temp files older than one day in {Path.GetTempPath()}? This cannot be undone.", "AXIOM", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        int count = 0, skipped = 0; long bytes = 0;
        foreach (var f in TempFiles())
            try { var size = f.Length; f.Delete(); count++; bytes += size; } catch { skipped++; }
        CleanReport = $"Deleted {count} files ({bytes / 1048576.0:F0} MB). Skipped {skipped} in use or protected.";
        Store.Log(CleanReport);
        Refresh();
    });

    static string ReadTopRam() => string.Join("\n", Process.GetProcesses()
        .GroupBy(p => p.ProcessName).Select(g => (g.Key, Mb: g.Sum(p => p.WorkingSet64) / 1048576.0))
        .OrderByDescending(x => x.Mb).Take(10).Select(x => $"{x.Mb,7:F0} MB   {x.Key}"));
}
