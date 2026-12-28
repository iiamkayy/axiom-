using System.IO;
using System.Text.Json;

namespace AxiomOptimizer;

public class Prefs
{
    public bool Snow { get; set; } = true;
    public bool Lights { get; set; } = true;
    public bool Decorations { get; set; } = true;
    public bool Countdown { get; set; } = true;
    public bool OnTop { get; set; }
    public bool Fullscreen { get; set; }
    public string Theme { get; set; } = "Christmas Red";
    public string Layout { get; set; } = "Left";
    public int UiScale { get; set; } = 100;
    public Dictionary<string, string> TesterKeys { get; set; } = new();
    public HashSet<string> Raid { get; set; } = ["c4", "dynamite", "rocket", "grass", "snow"];
    public bool RaidPopup { get; set; } = true;
    public string DiscordRole { get; set; } = "";
    public string Telegram { get; set; } = "";
    public bool SendAudio { get; set; }
    public string BarkKey { get; set; } = "";
    public string PhoneTopic { get; set; } = "";
    public string DiscordUser { get; set; } = "";
    public string Background { get; set; } = "";
    public string StartPage { get; set; } = "Display";

    public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Axiom");
    static readonly string FilePath = Path.Combine(Dir, "settings.json");
    public static Prefs Now { get; } = Load();

    static Prefs Load()
    {
        try { return JsonSerializer.Deserialize<Prefs>(File.ReadAllText(FilePath)) ?? new(); }
        catch { return new(); }
    }
    public void Save() { Directory.CreateDirectory(Dir); File.WriteAllText(FilePath, JsonSerializer.Serialize(this)); }
}
