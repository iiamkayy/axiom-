using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;

namespace AxiomOptimizer;

static class Updates
{
    public const string Version = "0.17";
    // https address of a small JSON file on your website:
    // {"version":"0.17","url":"https://...","testerVersion":"0.18","testerUrl":"https://..."}
    public const string ManifestUrl = "";

    public static async Task<string> Check()
    {
        if (!ManifestUrl.StartsWith("https://")) return "Updates are not set up yet.";
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            using var json = JsonDocument.Parse(await http.GetStringAsync(ManifestUrl));
            var early = Tester.Active && json.RootElement.TryGetProperty("testerVersion", out _);
            var latest = json.RootElement.GetProperty(early ? "testerVersion" : "version").GetString()!;
            var url = json.RootElement.GetProperty(early ? "testerUrl" : "url").GetString()!;
            if (System.Version.Parse(latest) <= System.Version.Parse(Version)) return "You have the latest version.";
            if (url.StartsWith("https://")) Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            return $"Version {latest} is available. The download page was opened.";
        }
        catch (Exception e) { return "Could not check: " + e.Message; }
    }
}
