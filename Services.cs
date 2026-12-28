using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Win32;

namespace AxiomOptimizer;

public record ServiceItem(string Id, string Title, string Info, bool Off)
{
    public string Action => Off ? "Undo" : "Turn off";
}

public class ServicesViewModel : PageViewModel, INotifyPropertyChanged
{
    static readonly (string Id, string Title, string Info)[] Optional =
    [
        ("DiagTrack", "Diagnostic data", "Stops: sending usage data to Microsoft. Windows Insider builds need it."),
        ("MapsBroker", "Offline maps", "Stops: downloaded maps in the Maps app."),
        ("Fax", "Fax", "Stops: sending and receiving faxes."),
        ("RetailDemo", "Store demo mode", "Stops: the shop display mode."),
        ("RemoteRegistry", "Remote Registry", "Stops: editing this PC's registry over a network."),
        ("lfsvc", "Location", "Stops: location in apps and Find my device."),
        ("wisvc", "Windows Insider", "Stops: getting preview builds of Windows."),
        ("WMPNetworkSvc", "Media Player sharing", "Stops: streaming your Media Player library to other devices."),
        ("PhoneSvc", "Phone service", "Stops: phone features in some calling apps."),
    ];

    public ServicesViewModel() : base("System", "Services", "", "", 5) => Load();

    public List<ServiceItem> Items { get; private set; } = new();

    static RegistryKey? Key(string id) => Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + id);

    // 2 automatic, 3 manual, 4 disabled.
    static string? Mode(string id)
    {
        using var k = Key(id);
        if (k?.GetValue("Start") is not int start) return null;
        return start == 2 ? (k.GetValue("DelayedAutostart") is 1 ? "delayed-auto" : "auto") : start == 4 ? "disabled" : "demand";
    }

    void Load()
    {
        Items = Optional.Where(s => Mode(s.Id) is { } m && (m != "disabled" || Store.Originals.ContainsKey("svc|" + s.Id)))
            .Select(s => new ServiceItem(s.Id, s.Title, s.Info, Mode(s.Id) == "disabled")).ToList();
        PropertyChanged?.Invoke(this, new(""));
    }

    // One administrator prompt for the whole batch, then check what really changed.
    void Change(IEnumerable<ServiceItem> items, bool off)
    {
        var list = items.ToList();
        if (list.Count == 0) return;
        var commands = new List<string>();
        foreach (var s in list)
        {
            if (off)
            {
                Store.Originals.TryAdd("svc|" + s.Id, Mode(s.Id));
                commands.Add($"sc config {s.Id} start= disabled & sc stop {s.Id}");
            }
            else if (Store.Originals.GetValueOrDefault("svc|" + s.Id) is "auto" or "delayed-auto" or "demand")
            {
                var old = Store.Originals["svc|" + s.Id]!;
                commands.Add($"sc config {s.Id} start= {old}" + (old == "demand" ? "" : $" & sc start {s.Id}"));
            }
        }
        Store.Save();
        using (var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c " + string.Join(" & ", commands)) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden })!)
            p.WaitForExit();
        foreach (var s in list)
        {
            var now = Mode(s.Id);
            var ok = off ? now == "disabled" : now == Store.Originals.GetValueOrDefault("svc|" + s.Id);
            if (ok && !off) Store.Originals.Remove("svc|" + s.Id);
            Store.Log($"Service {s.Title}: {(ok ? off ? "turned off" : "restored" : "change failed")}");
        }
        Store.Save();
        Load();
    }

    public Command Toggle => new(p => { var s = (ServiceItem)p!; Change([s], !s.Off); });
    public Command AllOff => new(_ => Change(Items.Where(s => !s.Off), true));
    public Command UndoAll => new(_ => Change(Items.Where(s => s.Off), false));
    public event PropertyChangedEventHandler? PropertyChanged;
}
