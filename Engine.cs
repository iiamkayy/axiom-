using System.Diagnostics;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;

namespace AxiomOptimizer;

static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Memory { public uint Length, Load; public ulong Total, Avail, TotalPage, AvailPage, TotalVirt, AvailVirt, AvailExt; }
    [StructLayout(LayoutKind.Sequential)]
    public struct Power { public byte Ac, Flag, Percent, Saver; public int Life, Full; }
    [StructLayout(LayoutKind.Explicit, Size = 220)]
    public struct DevMode
    {
        [FieldOffset(68)] public ushort Size; [FieldOffset(72)] public uint Fields;
        [FieldOffset(168)] public uint Bpp; [FieldOffset(172)] public uint Width;
        [FieldOffset(176)] public uint Height; [FieldOffset(184)] public uint Hz;
    }
    [DllImport("kernel32")] public static extern bool GlobalMemoryStatusEx(ref Memory m);
    [DllImport("kernel32")] public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32")] public static extern bool GetSystemPowerStatus(out Power p);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern bool EnumDisplaySettings(string? device, int mode, ref DevMode d);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int ChangeDisplaySettingsEx(string? device, ref DevMode d, IntPtr hwnd, int flags, IntPtr param);
}

class Monitor
{
    long _idle, _total;
    Dictionary<string, CounterSample> _gpu = new();

    public double Cpu()
    {
        Native.GetSystemTimes(out var idle, out var kernel, out var user);
        long total = kernel + user, dt = total - _total, di = idle - _idle;
        var first = _total == 0;
        (_idle, _total) = (idle, total);
        return first || dt <= 0 ? 0 : 100.0 * (dt - di) / dt;
    }

    public double? Gpu()
    {
        try
        {
            var data = new PerformanceCounterCategory("GPU Engine").ReadCategory()["Utilization Percentage"];
            var next = new Dictionary<string, CounterSample>();
            var perEngine = new Dictionary<string, double>();
            foreach (InstanceData i in data!.Values)
            {
                next[i.InstanceName] = i.Sample;
                if (!_gpu.TryGetValue(i.InstanceName, out var old)) continue;
                var at = i.InstanceName.IndexOf("luid", StringComparison.Ordinal);
                var engine = i.InstanceName[Math.Max(at, 0)..];
                perEngine[engine] = perEngine.GetValueOrDefault(engine) + CounterSample.Calculate(old, i.Sample);
            }
            _gpu = next;
            return perEngine.Count == 0 ? null : Math.Min(100, perEngine.Values.Max());
        }
        catch { return null; }
    }

    public static Native.Memory Ram()
    {
        var m = new Native.Memory { Length = (uint)Marshal.SizeOf<Native.Memory>() };
        Native.GlobalMemoryStatusEx(ref m);
        return m;
    }
}

public record Check(string Name, string Status, string Detail, bool CanFix = false, bool CanUndo = false);

static class Store
{
    static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Axiom");
    static readonly string File_ = Path.Combine(Dir, "originals.json");
    public static readonly Dictionary<string, string?> Originals =
        File.Exists(File_) ? JsonSerializer.Deserialize<Dictionary<string, string?>>(File.ReadAllText(File_))! : new();
    public static void Save() { Directory.CreateDirectory(Dir); File.WriteAllText(File_, JsonSerializer.Serialize(Originals)); }
    public static void Log(string text) { Directory.CreateDirectory(Dir); File.AppendAllText(Path.Combine(Dir, "history.txt"), $"{DateTime.Now:g}  {text}\n"); }
    public static string History => File.Exists(Path.Combine(Dir, "history.txt"))
        ? string.Join("\n", File.ReadLines(Path.Combine(Dir, "history.txt")).TakeLast(6).Reverse()) : "No changes recorded.";
}

static class Checks
{
    static Native.DevMode Mode(int n, out bool ok)
    {
        var d = new Native.DevMode { Size = 220 };
        ok = Native.EnumDisplaySettings(null, n, ref d);
        return d;
    }

    static uint MaxHz(Native.DevMode now)
    {
        var max = now.Hz;
        for (var n = 0; ; n++)
        {
            var d = Mode(n, out var ok);
            if (!ok) return max;
            if (d.Width == now.Width && d.Height == now.Height && d.Bpp == now.Bpp) max = Math.Max(max, d.Hz);
        }
    }

    public static void SetHz(bool undo)
    {
        var d = Mode(-1, out var ok);
        if (!ok || (undo && !Store.Originals.ContainsKey("hz"))) return;
        var old = d.Hz;
        d.Hz = undo ? uint.Parse(Store.Originals["hz"]!) : MaxHz(d);
        d.Fields = 0x40000 | 0x80000 | 0x100000 | 0x400000;
        if (Native.ChangeDisplaySettingsEx(null, ref d, 0, 2, 0) != 0) { Store.Log("Refresh rate change rejected by Windows"); return; }
        if (!undo) { Store.Originals.TryAdd("hz", old.ToString()); Store.Save(); }
        var result = Native.ChangeDisplaySettingsEx(null, ref d, 0, 1, 0);
        var verified = result == 0 && Mode(-1, out _).Hz == d.Hz;
        if (verified && undo) { Store.Originals.Remove("hz"); Store.Save(); }
        Store.Log($"Refresh rate {old} → {d.Hz} Hz: {(verified ? "verified" : "not verified")}");
    }

    static List<ManagementBaseObject> Wmi(string query)
    {
        using var s = new ManagementObjectSearcher(query);
        return s.Get().Cast<ManagementBaseObject>().ToList();
    }

    static Check Safe(string name, Func<Check> run)
    {
        try { return run(); } catch (Exception e) { return new(name, "Unknown", "Could not check: " + e.Message); }
    }

    public static Check[] Run() => [.. Basic(), .. LagChecks.Run()];

    static Check[] Basic() =>
    [
        Safe("Refresh rate", () =>
        {
            var d = Mode(-1, out var ok);
            if (!ok) return new("Refresh rate", "Unknown", "Windows did not report a display mode.");
            var max = MaxHz(d);
            var low = max >= 144 && d.Hz <= 60;
            return new("Refresh rate", low ? "Needs Attention" : d.Hz < max - 1 ? "Warning" : "Good",
                $"Main display: {d.Hz} Hz now, up to {max} Hz at this resolution.", d.Hz < max - 1, Store.Originals.ContainsKey("hz"));
        }),
        Safe("Power", () =>
        {
            Native.GetSystemPowerStatus(out var p);
            return p.Ac == 0 ? new("Power", "Needs Attention", "Running on battery. Plug in the charger before gaming.")
                : p.Ac == 1 ? new("Power", "Good", "Running on AC power.") : new("Power", "Unknown", "Power source not reported.");
        }),
        Safe("Storage", () =>
        {
            var c = new DriveInfo("C");
            var gb = c.AvailableFreeSpace / 1073741824.0;
            return new("Storage", gb < 10 ? "Needs Attention" : gb < c.TotalSize / 10737418240.0 ? "Warning" : "Good",
                $"{gb:F0} GB free on C:. If low, remove files or apps you no longer need.");
        }),
        Safe("Memory", () =>
        {
            var m = Wmi("SELECT Speed, ConfiguredClockSpeed FROM Win32_PhysicalMemory");
            var rated = m.Max(x => Convert.ToInt32(x["Speed"]));
            var now = m.Max(x => Convert.ToInt32(x["ConfiguredClockSpeed"]));
            return new("Memory", m.Count == 1 || now < rated ? "Warning" : "Good",
                $"{m.Count} module(s), running at {now}, reported rating {rated}. " +
                (m.Count == 1 ? "One module usually means single channel. " : "Channel mode is not verified. ") +
                "XMP/EXPO cannot be confirmed from Windows; check it in your BIOS.");
        }),
        Safe("Graphics driver", () => new("Graphics driver", "Unknown",
            string.Join("; ", Wmi("SELECT Name, DriverVersion FROM Win32_VideoController").Select(g => $"{g["Name"]} ({g["DriverVersion"]})"))
            + ". Compare with your GPU maker's download page; AXIOM does not check online yet.")),
        new("Display cable", "Unknown", "Windows cannot confirm the physical port. On a desktop with a graphics card, check the monitor cable is plugged into the card, not the motherboard."),
    ];
}

public record Reg(string Key, string Name, object Value);

public partial record Tweak(string Category, string Name, string Info, params Reg[] Values)
{
    static RegistryKey Hive(string key) => key.StartsWith(@"HKLM\") ? Registry.LocalMachine : Registry.CurrentUser;
    static string Sub(string key) => key.StartsWith(@"HKLM\") ? key[5..] : key;
    static object? Read(Reg r)
    {
        if (r.Key == "POW") return PowerPlan.Read(r.Name);
        using var k = Hive(r.Key).OpenSubKey(Sub(r.Key));
        return k?.GetValue(r.Name);
    }
    static string Id(Reg r) => $"reg|{r.Key}|{r.Name}";
    public bool IsOn => Values.All(r => Equals(Read(r), r.Value));
    public bool CanToggle => !IsOn || Values.All(r => Store.Originals.ContainsKey(Id(r)));
    public string State => "Current: " + string.Join(", ", Values.Select(r => Read(r)?.ToString() ?? "not set"))
        + "   Recommended: " + string.Join(", ", Values.Select(r => r.Value));

    public void Apply()
    {
        try
        {
            foreach (var r in Values)
            {
                var old = Read(r);
                if (r.Key == "POW")
                {
                    if (old is not int now) { Store.Log($"{Name}: not available on this PC"); return; }
                    Store.Originals.TryAdd(Id(r), PowerPlan.Active + ":" + now);
                }
                else
                {
                    if (old is not (null or int or string)) { Store.Log($"{Name}: skipped, unexpected value type"); return; }
                    Store.Originals.TryAdd(Id(r), old is null ? null : (old is int ? "d" : "s") + old);
                }
            }
            Store.Save();
            foreach (var r in Values)
            {
                if (r.Key == "POW") { PowerPlan.Write(PowerPlan.Active, r.Name, (int)r.Value); continue; }
                using var k = Hive(r.Key).CreateSubKey(Sub(r.Key));
                k.SetValue(r.Name, r.Value);
            }
            Store.Log($"{Name}: {(IsOn ? "applied and verified" : "failed")}");
        }
        catch (Exception x) when (x is UnauthorizedAccessException or System.Security.SecurityException)
        { Store.Log($"{Name}: Windows denied access (run as administrator)"); }
    }

    public void Undo()
    {
        if (!Values.All(r => Store.Originals.ContainsKey(Id(r)))) return;
        try
        {
            foreach (var r in Values)
            {
                var saved = Store.Originals[Id(r)];
                if (r.Key == "POW")
                {
                    var part = saved!.Split(':');
                    PowerPlan.Write(part[0], r.Name, int.Parse(part[1]));
                }
                else
                {
                    using var k = Hive(r.Key).CreateSubKey(Sub(r.Key));
                    if (saved is null) k.DeleteValue(r.Name, false);
                    else k.SetValue(r.Name, saved[0] == 'd' ? int.Parse(saved[1..]) : saved[1..]);
                }
                Store.Originals.Remove(Id(r));
            }
            Store.Save();
            Store.Log($"{Name}: restored");
        }
        catch (Exception x) when (x is UnauthorizedAccessException or System.Security.SecurityException)
        { Store.Log($"{Name}: not restored, run as administrator"); }
    }

    const string Cv = @"Software\Microsoft\Windows\CurrentVersion\";
    static readonly Tweak[] Base =
    [
        new("Visual", "Taskbar animations off", "Snappier taskbar.", new Reg(Cv + @"Explorer\Advanced", "TaskbarAnimations", 0)),
        new("Visual", "Menus open instantly", "Removes the menu delay.", new Reg(@"Control Panel\Desktop", "MenuShowDelay", "0")),
        new("Visual", "Minimize animations off", "Windows minimize without animation.", new Reg(@"Control Panel\Desktop\WindowMetrics", "MinAnimate", "0")),
        new("Visual", "Visual effects for performance", "Sets the performance preset.", new Reg(Cv + @"Explorer\VisualEffects", "VisualFXSetting", 2)),
        new("Visual", "Aero Peek off", "No desktop preview on hover.", new Reg(@"Software\Microsoft\Windows\DWM", "EnableAeroPeek", 0)),
        new("Input", "Toggle Keys shortcut off", "No Num Lock popup.", new Reg(@"Control Panel\Accessibility\ToggleKeys", "Flags", "58")),
        new("Input", "Filter Keys shortcut off", "No popup from holding Shift.", new Reg(@"Control Panel\Accessibility\Keyboard Response", "Flags", "122")),
        new("Windows", "Shortest key repeat delay", "Held keys repeat sooner.", new Reg(@"Control Panel\Keyboard", "KeyboardDelay", "0")),
        new("Gaming", "Optimizations for windowed games", "Lower latency in some windowed games.", new Reg(@"Software\Microsoft\DirectX\UserGpuPreferences", "DirectXUserGlobalSettings", "SwapEffectUpgradeEnable=1;")),
        new("Gaming", "Controller does not open Game Bar", "Stops the Xbox button overlay.", new Reg(@"Software\Microsoft\GameBar", "UseNexusForGameBarEnabled", 0)),
        new("Windows", "No startup app delay", "Startup apps open right after sign-in.", new Reg(Cv + @"Explorer\Serialize", "StartupDelayInMSec", 0)),
        new("Explorer", "Open to This PC", "Explorer starts at your drives.", new Reg(Cv + @"Explorer\Advanced", "LaunchTo", 1)),
        new("Explorer", "Show hidden files", "No FPS effect.", new Reg(Cv + @"Explorer\Advanced", "Hidden", 1)),
        new("Background", "No silently installed apps", "Stops suggested app installs.", new Reg(Cv + @"ContentDeliveryManager", "SilentInstalledAppsEnabled", 0)),
        new("Background", "Background Store apps off", "Some apps stop notifying.", new Reg(Cv + @"BackgroundAccessApplications", "GlobalUserDisabled", 1)),
        new("Start and Search", "Start suggestions off", "Removes suggested apps.", new Reg(Cv + @"ContentDeliveryManager", "SystemPaneSuggestionsEnabled", 0)),
        new("Start and Search", "Start recommendations off", "Fewer tips in Start.", new Reg(Cv + @"Explorer\Advanced", "Start_IrisRecommendations", 0)),
        new("Privacy", "Tailored experiences off", "No tips based on diagnostic data.", new Reg(Cv + @"Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 0)),
        new("Privacy", "Feedback requests off", "Windows stops asking for feedback.", new Reg(@"Software\Microsoft\Siuf\Rules", "NumberOfSIUFInPeriod", 0)),
        new("Privacy", "Typing data collection off", "Less personalized suggestions.", new Reg(@"Software\Microsoft\InputPersonalization", "RestrictImplicitTextCollection", 1)),
        new("Notifications", "Sync provider ads off", "No OneDrive ads in Explorer.", new Reg(Cv + @"Explorer\Advanced", "ShowSyncProviderNotifications", 0)),
        new("Start and Search", "Web results in search off", "Keeps Bing results out of Start search. Some Windows versions ignore this.", new Reg(Cv + "Search", "BingSearchEnabled", 0)),
        new("Start and Search", "Search highlights off", "Removes rotating content from the search box.", new Reg(Cv + "SearchSettings", "IsDynamicSearchBoxEnabled", 0)),
        new("Taskbar", "Hide taskbar search box", "Start menu search still works.", new Reg(Cv + "Search", "SearchboxTaskbarMode", 0)),
        new("Gaming", "Game Mode", "Lets Windows prioritize the game you are playing.", new Reg(@"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1)),
        new("Recording", "Game Bar capture off", "Stops Xbox Game Bar recording. You cannot record clips with it while on.", new Reg(Cv + "GameDVR", "AppCaptureEnabled", 0), new Reg(@"System\GameConfigStore", "GameDVR_Enabled", 0)),
        new("Input", "Pointer precision off", "Removes mouse acceleration. Takes effect after you sign out.", new Reg(@"Control Panel\Mouse", "MouseSpeed", "0"), new Reg(@"Control Panel\Mouse", "MouseThreshold1", "0"), new Reg(@"Control Panel\Mouse", "MouseThreshold2", "0")),
        new("Input", "Sticky Keys shortcut off", "Stops the five-Shift popup. Takes effect after you sign out.", new Reg(@"Control Panel\Accessibility\StickyKeys", "Flags", "506")),
        new("Visual", "Transparency off", "Turns off see-through effects. Little effect on FPS.", new Reg(Cv + @"Themes\Personalize", "EnableTransparency", 0)),
        new("Notifications", "Pop-up notifications off", "Hides app toasts. You may miss messages.", new Reg(Cv + "PushNotifications", "ToastEnabled", 0)),
        new("Privacy", "Advertising ID off", "Stops apps using your ad ID. No FPS effect.", new Reg(Cv + "AdvertisingInfo", "Enabled", 0)),
        new("Taskbar", "Hide Task View button", "Cosmetic. Win+Tab still works.", new Reg(Cv + @"Explorer\Advanced", "ShowTaskViewButton", 0)),
        new("Explorer", "Show file extensions", "Makes file types visible. No FPS effect.", new Reg(Cv + @"Explorer\Advanced", "HideFileExt", 0)),
    ];
}
