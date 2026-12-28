using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using Microsoft.Win32;

namespace AxiomOptimizer;

// Reads and writes settings of the active power plan (plugged-in values).
static class PowerPlan
{
    static Dictionary<string, int>? _cache;
    public static string Cfg(string args)
    {
        using var p = Process.Start(new ProcessStartInfo("powercfg", args) { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true })!;
        var text = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return text;
    }
    public static string Guid_(string text) => Regex.Match(text, "[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}").Value;
    public static string Active => Guid_(Cfg("/getactivescheme"));
    public static void Forget() => _cache = null;

    public static int? Read(string setting)
    {
        if (_cache == null)
        {
            _cache = new();
            var parts = Regex.Split(Cfg("/qh"), "([0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12})");
            for (var i = 1; i + 1 < parts.Length; i += 2)
            {
                var hex = Regex.Matches(parts[i + 1], "0x[0-9a-f]{8}");
                if (hex.Count >= 2) _cache[parts[i]] = unchecked((int)Convert.ToUInt32(hex[^2].Value, 16));
            }
        }
        return _cache.TryGetValue(setting.Split(' ')[1], out var v) ? v : null;
    }

    public static void Write(string plan, string setting, int value)
    {
        Cfg($"/setacvalueindex {plan} {setting} {value}");
        Cfg("/setactive " + Active);
        Forget();
    }
}

public partial record Tweak
{
    static readonly string[] Groups = ["Gaming", "Recording", "Power", "Input", "Windows", "Visual", "Explorer", "Taskbar", "Start and Search", "Notifications", "Background", "Privacy"];
    public static readonly Tweak[] All;
    // A static constructor runs after both files have set up their fields.
    static Tweak() => All = Base.Concat(Extra()).OrderBy(t => Array.IndexOf(Groups, t.Category)).ToArray();

    static IEnumerable<Tweak> Extra()
    {
        const string usb = "2a737441-1930-4402-8d77-b2bebba308a3", cpu = "54533251-82be-4824-96c1-47b60b740d00", sleep = "238c9fa8-0aad-41ed-83f4-97be242c8f20";
        foreach (var (name, info, setting, value) in new (string, string, string, int)[]
        {
            ("USB selective suspend off", "USB devices stay awake.", usb + " 48e6b7a6-50f5-4782-a5d4-53bb8f07e226", 0),
            ("USB 3 link power saving off", "Full-power USB 3 link.", usb + " d4e98f31-5ffe-4ce1-be31-1b38b384c009", 0),
            ("PCIe power saving off", "Link state power management off for the GPU.", "501a4d13-42af-4429-9fd1-a8218c268e20 ee12f906-d277-404b-b6da-e5fa1a576df5", 0),
            ("Core parking off", "Keeps all CPU cores ready.", cpu + " 0cc5b647-c1df-4637-891a-dec35c318583", 100),
            ("Minimum processor state 100%", "More heat and power use.", cpu + " 893dee8e-2bef-41e0-89c6-b55d0929964c", 100),
            ("Maximum processor state 100%", "No CPU cap.", cpu + " bc5038f7-23e0-4960-96da-33abaf5935ec", 100),
            ("Aggressive processor boost", "Boosts clocks sooner.", cpu + " be337238-0d82-4146-a960-4f3749d470c7", 2),
            ("Active cooling", "Speeds fans before slowing the CPU.", cpu + " 94d3a615-a899-4ac5-ae2b-e4d8f634367f", 1),
            ("Favor performance over energy", "Energy preference set to performance.", cpu + " 36687f9e-e3a5-4dbf-b1dc-15eb381c6863", 0),
            ("Disks never sleep", "No spin-up pauses.", "0012ee47-9041-4b5d-9b77-535fba8b1442 6738e2c4-e8a5-4a42-b16a-e040e769756e", 0),
            ("No sleep when plugged in", "PC stays awake.", sleep + " 29f6c1db-86da-48c5-9fdb-f2b67b1f44da", 0),
            ("No hibernate when plugged in", "PC stays awake.", sleep + " 9d7815a6-7ee4-497e-8888-515a05f02364", 0),
            ("Hybrid sleep off", "Simpler sleep behavior.", sleep + " 94ac6d29-73ce-41a6-809f-6363ba21b47e", 0),
            ("Wake timers off", "Nothing wakes the PC on a schedule.", sleep + " bd3b718a-0680-4d9d-8ab2-e1d2b4ac806d", 0),
            ("Screen stays on", "Turn your screen off yourself to avoid burn-in.", "7516b95f-f776-4464-8c53-06167f40cc99 3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e", 0),
            ("Wi-Fi full performance", "Can steady ping on Wi-Fi.", "19cbb8fa-5279-450e-9fac-8a3d5fedd0c1 12bbebe6-58d6-4636-95bb-3217ef867c1a", 0),
        }) yield return new("Power", name, info, new Reg("POW", setting, value));

        const string profile = @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
        yield return new("Power", "Power throttling off", "Needs administrator. Restart the PC to apply.", new Reg(@"HKLM\SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", 1));
        yield return new("Gaming", "Game task priority", "Needs administrator. Raises the Windows multimedia 'Games' task.", new Reg(profile + @"\Tasks\Games", "GPU Priority", 8), new Reg(profile + @"\Tasks\Games", "Priority", 6), new Reg(profile + @"\Tasks\Games", "Scheduling Category", "High"));
        yield return new("Gaming", "Less CPU reserved for background", "Needs administrator. Multimedia system responsiveness 10.", new Reg(profile, "SystemResponsiveness", 10));

        // group | name | key | value name | data ('text) | note
        const string table = """
            0|Allow Game Mode|G|AllowAutoGameMode|1
            0|Game Bar welcome panel off|G|ShowStartupPanel|0
            1|Background recording off|R|HistoricalCaptureEnabled|0|Stops always-on clip capture.
            1|Capture audio off|R|AudioCaptureEnabled|0
            1|Capture mouse cursor off|R|CursorCaptureEnabled|0
            3|Fastest key repeat|Control Panel\Keyboard|KeyboardSpeed|'31
            3|Mouse trails off|Control Panel\Mouse|MouseTrails|'0
            3|Touch keyboard autocorrect off|Software\Microsoft\TabletTip\1.7|EnableAutocorrection|0
            4|Clipboard history off|Software\Microsoft\Clipboard|EnableClipboardHistory|0
            4|AutoPlay off|X\AutoplayHandlers|DisableAutoplay|1
            4|Snap assist suggestions off|A|SnapAssist|0
            4|Shake to minimize off|A|DisallowShaking|1
            5|Icon label shadows off|A|ListviewShadow|0
            5|Selection rectangle effect off|A|ListviewAlphaSelect|0
            5|Window contents hidden while dragging|Control Panel\Desktop|DragFullWindows|'0
            6|Separate Explorer process|A|SeparateProcess|1
            6|Hide recent files|X|ShowRecent|0
            6|Hide frequent folders|X|ShowFrequent|0
            6|Compact file view|A|UseCompactMode|1
            7|Hide Copilot button|A|ShowCopilotButton|0
            7|Hide chat button|A|TaskbarMn|0
            7|Hide People button|A\People|PeopleBand|0
            8|Do not track app launches|A|Start_TrackProgs|0
            8|Do not track recent documents|A|Start_TrackDocs|0
            8|Device search history off|S|IsDeviceSearchHistoryEnabled|0
            8|Cloud search off|S|IsMSACloudSearchEnabled|0
            9|No notifications on lock screen|N|NOC_GLOBAL_SETTING_ALLOW_TOASTS_ABOVE_LOCK|0
            9|Notification sounds off|N|NOC_GLOBAL_SETTING_ALLOW_NOTIFICATION_SOUND|0
            9|Finish-setup reminders off|C\UserProfileEngagement|ScoobeSystemSettingEnabled|0
            9|Windows tips off|M|SubscribedContent-338389Enabled|0
            10|Preinstalled app promotions off|M|PreInstalledAppsEnabled|0
            10|Maker app promotions off|M|OemPreInstalledAppsEnabled|0
            10|Soft landing tips off|M|SoftLandingEnabled|0
            11|Settings suggestions off|M|SubscribedContent-338393Enabled|0
            11|Websites cannot read language list|Control Panel\International\User Profile|HttpAcceptLanguageOptOut|1
            11|Online speech recognition off|Software\Microsoft\Speech_OneCore\Settings\OnlineSpeechPrivacy|HasAccepted|0|Voice typing stops working.
            11|Handwriting data collection off|Software\Microsoft\InputPersonalization|RestrictImplicitInkCollection|1
            11|Contact harvesting off|Software\Microsoft\InputPersonalization\TrainedDataStore|HarvestContacts|0
            """;
        var keys = new Dictionary<string, string>
        {
            ["G"] = @"Software\Microsoft\GameBar", ["R"] = Cv + "GameDVR", ["A"] = Cv + @"Explorer\Advanced", ["X"] = Cv + "Explorer",
            ["S"] = Cv + "SearchSettings", ["N"] = Cv + @"Notifications\Settings", ["C"] = Cv.TrimEnd('\\'), ["M"] = Cv + "ContentDeliveryManager",
        };
        foreach (var line in table.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var f = line.Split('|');
            var cut = f[2].IndexOf('\\');
            var head = cut < 0 ? f[2] : f[2][..cut];
            var key = keys.TryGetValue(head, out var full) ? full + (cut < 0 ? "" : f[2][cut..]) : f[2];
            object value = f[4].StartsWith('\'') ? f[4][1..] : int.Parse(f[4]);
            yield return new(Groups[int.Parse(f[0])], f[1], f.Length > 5 ? f[5] : "Preference. Little or no FPS effect.", new Reg(key, f[3], value));
        }
    }
}

static class LagChecks
{
    public static IEnumerable<Check> Run()
    {
        var found = new List<Check>();
        void Add(string name, bool bad, string problem, string fine) => found.Add(new(name, bad ? "Warning" : "Good", bad ? problem : fine));
        try
        {
            var plan = PowerPlan.Cfg("/getactivescheme");
            Add("Power plan", !plan.Contains("8c5e7fda") && !plan.Contains("AXIOM"), "Not on High performance, so the CPU may clock down. Use Game Focus on the Tweaks page.", "Performance plan is active.");
            foreach (var n in new[] { "Game Mode", "Background recording off", "Game Bar capture off" })
                if (Tweak.All.FirstOrDefault(t => t.Name == n) is { } t) Add(n.Replace(" off", ""), !t.IsOn, "Not set for gaming. Turn on \"" + n + "\" in Tweaks.", "Set for gaming.");
            var before = Process.GetProcesses().ToDictionary(p => p.Id, p => Time(p));
            Thread.Sleep(1000);
            var busy = Process.GetProcesses().Where(p => p.Id != Environment.ProcessId && before.ContainsKey(p.Id))
                .Select(p => (p.ProcessName, Load: (Time(p) - before[p.Id]) / 10 / Environment.ProcessorCount)).Where(x => x.Load >= 5)
                .OrderByDescending(x => x.Load).Take(4).Select(x => $"{x.ProcessName} {x.Load:F0}%").ToList();
            Add("Busy programs", busy.Count > 0, "Using CPU right now: " + string.Join(", ", busy) + ". Close what you do not need.", "No program is using 5% CPU or more.");
            var overlays = new[] { "obs64", "Discord", "Medal", "Overwolf", "NVIDIA Share", "NVIDIA Overlay", "wallpaper64" }.Where(n => Process.GetProcessesByName(n).Length > 0).ToList();
            Add("Overlays and recorders", overlays.Count > 0, "Running: " + string.Join(", ", overlays) + ". Their overlay or capture can cost FPS.", "None of the common ones are running.");
            var ram = Monitor.Ram();
            Add("Memory use", ram.Load > 75, $"{ram.Load}% of RAM is in use, which can cause stutter.", $"{ram.Load}% in use.");
            Add("Memory size", ram.Total < 15_000_000_000, "Less than 16 GB can limit newer games.", "16 GB or more.");
        }
        catch (Exception e) { found.Add(new("FPS scan", "Unknown", "Part of the scan failed: " + e.Message)); }
        return found;
    }
    // Milliseconds of CPU time; protected processes report zero.
    static double Time(Process p) { try { return p.TotalProcessorTime.TotalMilliseconds; } catch { return 0; } }
}

public partial class MainViewModel
{
    public string FocusStatus { get; private set; } = Store.Originals.ContainsKey("focus") ? "Game Focus is on." : "Game Focus: custom performance plan, Game Mode, recording off and high priority for your game.";

    public Command Focus => new(_ =>
    {
        var old = PowerPlan.Active;
        if (!Store.Originals.ContainsKey("axplan"))
        {
            var made = PowerPlan.Guid_(PowerPlan.Cfg("/duplicatescheme 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c"));
            if (made == "") made = PowerPlan.Guid_(PowerPlan.Cfg("/duplicatescheme " + old));
            if (made != "")
            {
                PowerPlan.Cfg($"/changename {made} \"AXIOM Performance\"");
                Store.Originals["axold"] = old;
                Store.Originals["axplan"] = made;
                PowerPlan.Cfg("/setactive " + made);
                PowerPlan.Forget();
            }
        }
        Store.Originals["focus"] = "1";
        Store.Save();
        foreach (var t in Tweak.All) if (t.Category is "Gaming" or "Recording" or "Power" && !t.IsOn) t.Apply();
        FocusStatus = "Game Focus is on. " + (Store.Originals.ContainsKey("axplan") ? "AXIOM Performance plan created. " : "Custom plan could not be created. ")
            + "Game priority is raised while AXIOM is open.";
        Refresh();
    });

    void RestorePlan()
    {
        Store.Originals.Remove("focus");
        SetPriority(ProcessPriorityClass.Normal);
        if (Store.Originals.GetValueOrDefault("axplan") is { } made)
        {
            var old = Store.Originals["axold"]!;
            PowerPlan.Cfg("/setactive " + old);
            if (PowerPlan.Active == old)
            {
                PowerPlan.Cfg("/delete " + made);
                Store.Originals.Remove("axplan");
                Store.Originals.Remove("axold");
            }
        }
        PowerPlan.Forget();
        Store.Save();
        FocusStatus = "Game Focus is off.";
    }

    // Anti-cheat may refuse this; that is left alone.
    void SetPriority(ProcessPriorityClass level)
    {
        foreach (var game in KnownGames)
            foreach (var p in Process.GetProcessesByName(game.Process))
                try { if (p.PriorityClass != level) p.PriorityClass = level; } catch { }
    }

    public Command Elevate => new(_ =>
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" });
            Application.Current.Shutdown();
        }
        catch (System.ComponentModel.Win32Exception) { }
    });
}

public partial class SettingsViewModel
{
    public Command ChooseBackground => new(_ =>
    {
        var dialog = new OpenFileDialog { Filter = "Pictures|*.png;*.jpg;*.jpeg;*.bmp;*.jfif" };
        if (dialog.ShowDialog() != true) return;
        Directory.CreateDirectory(Prefs.Dir);
        var copy = Path.Combine(Prefs.Dir, "background" + Path.GetExtension(dialog.FileName));
        if (!string.Equals(copy, dialog.FileName, StringComparison.OrdinalIgnoreCase)) File.Copy(dialog.FileName, copy, true);
        Change(p => p.Background = copy);
    });
    public Command DefaultBackground => new(_ => Change(p => p.Background = ""));
}
