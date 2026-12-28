using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Windows;

namespace AxiomOptimizer;

// Measures frame times with PresentMon, which reads Windows graphics events only.
public class FpsViewModel : PageViewModel, INotifyPropertyChanged
{
    const string Url = "https://github.com/GameTechDev/PresentMon/releases/download/v2.3.1/PresentMon-2.3.1-x64.exe";
    static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Axiom");
    static readonly string Runs = Path.Combine(Dir, "fps.txt");
    bool _busy;

    public FpsViewModel() : base("Measure", "FPS test", "", "", 6) { }

    public string[] Games { get; private set; } = [];
    public string? Game { get; set; }
    public string Status { get; private set; } = "Start your game, press Find games, pick it, then measure.";
    public string History => File.Exists(Runs) ? string.Join("\n", File.ReadLines(Runs).TakeLast(10).Reverse()) : "No runs yet.";

    public Command Refresh => new(_ =>
    {
        Games = Process.GetProcesses().Where(p => p.MainWindowHandle != IntPtr.Zero && p.Id != Environment.ProcessId)
            .Where(p => MainViewModel.KnownGames.Any(g => g.Process.Equals(p.ProcessName, StringComparison.OrdinalIgnoreCase)))
            .Select(p => p.ProcessName + ".exe").Distinct().Order().ToArray();
        Update(Status);
    });

    public Command Measure => new(async _ =>
    {
        if (_busy) return;
        if (Game == null || Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Game)).Length == 0) { Update("Pick a game that is running."); return; }
        _busy = true;
        try
        {
            var tool = Path.Combine(AppContext.BaseDirectory, "PresentMon.exe");
            if (!File.Exists(tool)) tool = Path.Combine(Dir, "PresentMon.exe");
            if (!File.Exists(tool))
            {
                if (MessageBox.Show("Download PresentMon 2.3.1, the free open source frame timer, from its GitHub page?", "AXIOM", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                Update("Downloading PresentMon…");
                using var http = new HttpClient();
                Directory.CreateDirectory(Dir);
                await File.WriteAllBytesAsync(tool, await http.GetByteArrayAsync(Url));
            }
            var csv = Path.Combine(Dir, "frames.csv");
            File.Delete(csv);
            Update("Switch to your game now. Measuring starts in 10 seconds and runs for 60.");
            var start = new ProcessStartInfo(tool, $"--process_name \"{Game}\" --output_file \"{csv}\" --delay 10 --timed 60 --terminate_after_timed --v1_metrics --no_console_stats --session_name AxiomFps")
            { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
            using (var p = Process.Start(start)!) await p.WaitForExitAsync();
            if (!File.Exists(csv)) { Update("No frames were recorded. Keep the game in front while measuring."); return; }
            var lines = File.ReadAllLines(csv);
            var header = lines[0].Split(',').ToList();
            int time = header.FindIndex(h => h.Equals("msBetweenPresents", StringComparison.OrdinalIgnoreCase)),
                chain = header.FindIndex(h => h.Equals("SwapChainAddress", StringComparison.OrdinalIgnoreCase));
            var frames = lines.Skip(1).Select(l => l.Split(',')).Where(c => c.Length == header.Count)
                .GroupBy(c => c[chain]).OrderByDescending(g => g.Count()).FirstOrDefault()?
                .Select(c => double.TryParse(c[time], CultureInfo.InvariantCulture, out var ms) ? ms : 0).Where(ms => ms > 0).OrderDescending().ToList();
            if (frames == null || frames.Count < 100) { Update("Too few frames to measure. Keep the game in front."); return; }
            var average = 1000 / frames.Average();
            var low = 1000 / frames.Take(Math.Max(1, frames.Count / 100)).Average();
            File.AppendAllText(Runs, $"{DateTime.Now:g}  {Game}: average {average:F0} FPS, 1% low {low:F0} FPS\n");
            Update("Done. Run it again after a change, in the same place in the game.");
        }
        catch (Exception e) { Update("Could not measure: " + e.Message); }
        finally { _busy = false; }
    });

    void Update(string status) { Status = status; PropertyChanged?.Invoke(this, new("")); }
    public event PropertyChangedEventHandler? PropertyChanged;
}
