using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using NAudio.Wave;

namespace AxiomOptimizer;

// Compares the shape of recent audio with the sample clips; loudness does not matter.
public class Detector
{
    const int Size = 2048, Hop = 1024, Bands = 24;
    record Template(int Kind, double[][] Shape, double[] Envelope);
    public static readonly (string File, string Alert, bool Step)[] Kinds =
    [
        ("c4", "C4 EXPLOSION DETECTED", false), ("dynamite", "DYNAMITE EXPLOSION DETECTED", false), ("rocket", "ROCKET EXPLOSION DETECTED", false), ("rocket_game", "ROCKET EXPLOSION DETECTED", false),
    ];
    readonly List<Template> _templates = new();
    readonly List<(double[] Bands, double Loud)> _recent = new();
    readonly List<float> _buffer = new();
    readonly long[] _quiet = new long[Kinds.Length];
    long _frame, _decide;
    int _best = -1;
    double _bestScore;
    public double Offset;
    readonly float[] _ring = new float[48000 * 6];
    int _at;
    // Call only from the thread that feeds the detector.
    public byte[] Recording()
    {
        using var stream = new MemoryStream();
        using (var writer = new WaveFileWriter(stream, new WaveFormat(48000, 16, 1)))
            for (var i = 0; i < _ring.Length; i++) writer.WriteSample(Math.Clamp(_ring[(_at + i) % _ring.Length], -1f, 1f));
        return stream.ToArray();
    }
    public event Action<int, double>? Heard;

    public Detector()
    {
        for (var kind = 0; kind < Kinds.Length; kind++)
        {
            var (file, _, step) = Kinds[kind];
            using var stream = Application.GetResourceStream(new Uri($"pack://application:,,,/Assets/Sounds/{file}.wav")).Stream;
            using var reader = new WaveFileReader(stream);
            var source = reader.ToSampleProvider();
            var channels = source.WaveFormat.Channels;
            var samples = new List<float>();
            var block = new float[4096 * channels];
            for (int n; (n = source.Read(block, 0, block.Length)) > 0;)
                for (var i = 0; i + channels <= n; i += channels) samples.Add(Enumerable.Range(0, channels).Sum(c => block[i + c]) / channels);
            var frames = new List<(double[] Bands, double Loud)>();
            var all = samples.ToArray();
            for (var i = 0; i + Size <= all.Length; i += Hop) frames.Add(Analyze(all.AsSpan(i, Size)));
            var top = frames.Max(f => f.Loud);
            // Footsteps are picked against the clip's typical level, so one loud step does not hide the rest.
            var audible = frames.Select(f => f.Loud).Where(l => l > -20).Order().ToArray();
            var cut = step ? audible[audible.Length / 2] + 5 : top - 18;
            var length = step ? 14 : 48;
            for (var i = 0; i < frames.Count - length;)
            {
                if (frames[i].Loud <= cut) { i++; continue; }
                var start = Math.Max(0, i - 2);
                var (shape, envelope) = Shape(frames, start, length);
                _templates.Add(new(kind, shape, envelope));
                i = start + length;
                if (!step) break;
            }
        }
    }

    static (double[], double) Analyze(ReadOnlySpan<float> x)
    {
        var f = new Complex[Size];
        for (var i = 0; i < Size; i++) f[i] = x[i] * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / Size));
        for (int i = 1, j = 0; i < Size; i++)
        {
            var bit = Size >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j |= bit;
            if (i < j) (f[i], f[j]) = (f[j], f[i]);
        }
        for (var len = 2; len <= Size; len <<= 1)
        {
            var root = Complex.FromPolarCoordinates(1, -2 * Math.PI / len);
            for (var i = 0; i < Size; i += len)
            {
                var w = Complex.One;
                for (var j = 0; j < len / 2; j++, w *= root)
                {
                    Complex a = f[i + j], b = f[i + j + len / 2] * w;
                    f[i + j] = a + b;
                    f[i + j + len / 2] = a - b;
                }
            }
        }
        var bands = new double[Bands];
        double total = 0;
        for (var band = 0; band < Bands; band++)
        {
            int from = (int)(60 * Math.Pow(200, band / (double)Bands) * Size / 48000), to = (int)(60 * Math.Pow(200, (band + 1) / (double)Bands) * Size / 48000);
            double sum = 0;
            for (var k = from; k < Math.Max(from + 1, to); k++) sum += f[k].Real * f[k].Real + f[k].Imaginary * f[k].Imaginary;
            bands[band] = 10 * Math.Log10(sum + 1e-9);
            total += sum;
        }
        return (bands, 10 * Math.Log10(total + 1e-9));
    }

    static void Normalize(IEnumerable<double[]> rows)
    {
        var mean = rows.SelectMany(r => r).Average();
        var norm = Math.Sqrt(rows.SelectMany(r => r).Sum(v => (v - mean) * (v - mean))) + 1e-9;
        foreach (var row in rows)
            for (var i = 0; i < row.Length; i++) row[i] = (row[i] - mean) / norm;
    }

    static (double[][], double[]) Shape(List<(double[] Bands, double Loud)> frames, int start, int length)
    {
        var floor = Enumerable.Range(start, length).Max(i => frames[i].Bands.Max()) - 40;
        var shape = Enumerable.Range(start, length).Select(i => frames[i].Bands.Select(v => Math.Max(v, floor)).ToArray()).ToArray();
        Normalize(shape);
        var envelope = shape.Select(r => r.Average()).ToArray();
        Normalize(new[] { envelope });
        return (shape, envelope);
    }

    // Mono samples at 48 kHz.
    public void Feed(float sample)
    {
        _buffer.Add(sample);
        _ring[_at] = sample;
        _at = (_at + 1) % _ring.Length;
        if (_buffer.Count < Size) return;
        _recent.Add(Analyze(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_buffer)));
        _buffer.RemoveRange(0, Hop);
        if (_recent.Count > 48) _recent.RemoveAt(0);
        _frame++;
        foreach (var group in _templates.GroupBy(t => t.Shape.Length))
        {
            var start = _recent.Count - group.Key;
            if (start < 0 || !_recent.Skip(start).Any(f => f.Loud > -5)) continue;
            var (shape, envelope) = Shape(_recent, start, group.Key);
            foreach (var t in group)
            {
                double score = 0, timing = 0;
                for (var i = 0; i < group.Key; i++)
                {
                    timing += envelope[i] * t.Envelope[i];
                    for (var b = 0; b < Bands; b++) score += shape[i][b] * t.Shape[i][b];
                }
                var step = Kinds[t.Kind].Step;
                if (timing < 0.6 || score < (step ? 0.80 : 0.90) + Offset || _frame < _quiet[t.Kind]) continue;
                if (_best < 0) _decide = _frame + 25;
                if (score > _bestScore) (_best, _bestScore) = (t.Kind, score);
            }
        }
        // Wait half a second so the closest of the similar explosions wins.
        if (_best < 0 || _frame < _decide) return;
        for (var k = 0; k < Kinds.Length; k++)
            if (Kinds[k].Step == Kinds[_best].Step) _quiet[k] = _frame + 190;
        Heard?.Invoke(_best, _bestScore);
        (_best, _bestScore) = (-1, 0);
    }
}

public class RaidViewModel() : PageViewModel("App", "Raid Alarm", "", "", 0), INotifyPropertyChanged
{
    WasapiLoopbackCapture? _capture;
    Window? _popup;

    public bool C4 { get => Has("c4"); set => Choose("c4", value); }
    public bool Dynamite { get => Has("dynamite"); set => Choose("dynamite", value); }
    public bool Rocket { get => Has("rocket"); set => Choose("rocket", value); }
    static bool Has(string key) => Prefs.Now.Raid.Contains(key);
    static void Choose(string key, bool on)
    {
        if (on) Prefs.Now.Raid.Add(key); else Prefs.Now.Raid.Remove(key);
        Prefs.Now.Save();
    }

    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    static readonly string HookFile = Path.Combine(Prefs.Dir, "webhook.bin");
    DateTime _lastSent;
    public string Webhook { get; set; } = "";
    public string DiscordStatus { get; private set; } = File.Exists(HookFile) ? "Discord alerts are on." : "Discord alerts are off.";

    void SayDiscord(string text) { DiscordStatus = text; Notify(); }

    async Task Send(string alert, bool test = false, byte[]? audio = null)
    {
        try
        {
            // At most one message every 15 seconds, so a long fight does not flood the channel.
            if (!File.Exists(HookFile) || (!test && DateTime.Now - _lastSent < TimeSpan.FromSeconds(15))) return;
            if (!test) _lastSent = DateTime.Now;
            var url = Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(HookFile), null, DataProtectionScope.CurrentUser));
            string user = Prefs.Now.DiscordUser, role = Prefs.Now.DiscordRole;
            var message = new
            {
                content = ((role.Length > 0 ? $"<@&{role}> " : "") + (user.Length > 0 ? $"<@{user}>" : "")).Trim(),
                allowed_mentions = new
                {
                    parse = Array.Empty<string>(),
                    users = user.Length > 0 ? new[] { user } : Array.Empty<string>(),
                    roles = role.Length > 0 ? new[] { role } : Array.Empty<string>(),
                },
                username = "AXIOM Raid Alarm",
                embeds = new[] { new { title = "🚨 " + alert, description = test ? "This is a test." : "Heard on the PC just now.", color = 0xB00E26, timestamp = DateTime.UtcNow.ToString("o") } },
            };
            using var form = new MultipartFormDataContent();
            form.Add(new StringContent(JsonSerializer.Serialize(message), Encoding.UTF8, "application/json"), "payload_json");
            if (audio != null && Prefs.Now.SendAudio) form.Add(new ByteArrayContent(audio), "files[0]", "alert.wav");
            using var response = await Http.PostAsync(url, form);
            SayDiscord(response.IsSuccessStatusCode ? $"Sent to Discord at {DateTime.Now:T}." : $"Discord returned {(int)response.StatusCode}.");
        }
        catch (Exception e) { SayDiscord("Could not send to Discord: " + e.Message); }
    }

    static readonly string LastFile = Path.Combine(Prefs.Dir, "last-alert.wav");
    DateTime _muteUntil, _lastCall;
    System.Media.SoundPlayer? _player;
    public string RoleId
    {
        get => Prefs.Now.DiscordRole;
        set { Prefs.Now.DiscordRole = new string(value.Where(char.IsAsciiDigit).ToArray()); Prefs.Now.Save(); }
    }
    public bool SendAudio { get => Prefs.Now.SendAudio; set { Prefs.Now.SendAudio = value; Prefs.Now.Save(); } }

    public Command PlayLast => new(_ =>
    {
        if (!File.Exists(LastFile)) { Status = "No alert has been recorded yet."; Notify(); return; }
        _muteUntil = DateTime.Now.AddSeconds(10); // so the playback does not set off the alarm
        _player = new System.Media.SoundPlayer(LastFile);
        _player.Play();
    });

    public string TelegramName { get => Prefs.Now.Telegram; set { Prefs.Now.Telegram = value.Trim(); Prefs.Now.Save(); } }
    public string CallStatus { get; private set; } = "";

    // CallMeBot is a free third-party service that places a Telegram voice call.
    async Task Call(string alert, bool test = false)
    {
        try
        {
            if (Prefs.Now.Telegram.Length == 0 || (!test && DateTime.Now - _lastCall < TimeSpan.FromMinutes(2))) return;
            if (!test) _lastCall = DateTime.Now;
            var text = Uri.EscapeDataString($"Axiom raid alarm. {alert}. Wake up.");
            using var response = await Http.GetAsync($"https://api.callmebot.com/start.php?user={Uri.EscapeDataString(Prefs.Now.Telegram)}&text={text}&lang=en-US-Standard-B&rpt=3");
            CallStatus = response.IsSuccessStatusCode ? $"Call requested at {DateTime.Now:T}. If your phone does not ring, check the setup steps." : $"Call service returned {(int)response.StatusCode}.";
        }
        catch (Exception e) { CallStatus = "Could not start the call: " + e.Message; }
        Notify();
    }
    public Command TestCall => new(async _ =>
    {
        if (Prefs.Now.Telegram.Length == 0) { CallStatus = "Enter your Telegram username first."; Notify(); return; }
        CallStatus = "Calling…"; Notify();
        await Call("Test call", true);
    });

    public Command SaveHook => new(_ =>
    {
        var url = Webhook.Trim();
        if (!url.StartsWith("https://discord.com/api/webhooks/")) { SayDiscord("That is not a Discord webhook link."); return; }
        Directory.CreateDirectory(Prefs.Dir);
        File.WriteAllBytes(HookFile, ProtectedData.Protect(Encoding.UTF8.GetBytes(url), null, DataProtectionScope.CurrentUser));
        Webhook = "";
        SayDiscord("Saved. Press Send test.");
    });
    public Command TestHook => new(async _ => { if (!File.Exists(HookFile)) SayDiscord("Save a webhook first."); else await Send("Test alert", true); });
    public Command RemoveHook => new(_ => { File.Delete(HookFile); SayDiscord("Discord alerts are off."); });

    public bool Popup { get => Prefs.Now.RaidPopup; set { Prefs.Now.RaidPopup = value; Prefs.Now.Save(); } }
    public string UserId
    {
        get => Prefs.Now.DiscordUser;
        set { Prefs.Now.DiscordUser = new string(value.Where(char.IsAsciiDigit).ToArray()); Prefs.Now.Save(); }
    }

    DateTime _lastPhone;
    // The random topic name works like a password: anyone who knows it can read or send these alerts.
    public string Topic => Prefs.Now.PhoneTopic;
    public string PhoneStatus { get; private set; } = Prefs.Now.PhoneTopic.Length > 0 || Prefs.Now.BarkKey.Length > 0 ? "Phone alarm is on." : "Phone alarm is off.";
    void SayPhone(string text) { PhoneStatus = text; Notify(); }

    async Task Phone(string alert, bool test = false)
    {
        try
        {
            if ((Topic.Length == 0 && Prefs.Now.BarkKey.Length == 0)) return;
            if (!test && DateTime.Now - _lastPhone < TimeSpan.FromSeconds(30)) { SayPhone($"{alert}: phone alarm already sent at {_lastPhone:T}."); return; }
            if (!test) _lastPhone = DateTime.Now;
            if (Prefs.Now.BarkKey.Length > 0)
            {
                // iPhone: a critical alert at full volume, with the sound repeated like a call.
                using var reply = await Http.PostAsJsonAsync("https://api.day.app/push", new
                {
                    device_key = Prefs.Now.BarkKey, title = "AXIOM Raid Alarm", body = alert,
                    level = "critical", volume = 10, sound = "alarm", call = "1",
                });
                SayPhone(reply.IsSuccessStatusCode ? $"iPhone alarm sent at {DateTime.Now:T}." : $"Bark returned {(int)reply.StatusCode}. Check your link.");
            }
            if (Topic.Length == 0) return;
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://ntfy.sh/" + Topic) { Content = new StringContent(alert) };
            request.Headers.Add("Title", "AXIOM Raid Alarm");
            request.Headers.Add("Priority", "urgent");
            request.Headers.Add("Tags", "rotating_light");
            using var response = await Http.SendAsync(request);
            SayPhone(response.IsSuccessStatusCode ? $"Phone alarm sent at {DateTime.Now:T}." : $"The alarm service returned {(int)response.StatusCode}.");
        }
        catch (Exception e) { SayPhone("Could not reach your phone: " + e.Message); }
    }

    public string BarkLink { get; set; } = "";
    public Command SaveBark => new(_ =>
    {
        // Accepts the test link the Bark app shows, such as https://api.day.app/KEY/...
        var link = BarkLink.Trim();
        var key = Uri.TryCreate(link, UriKind.Absolute, out var url) && url.Host == "api.day.app" ? url.Segments.ElementAtOrDefault(1)?.Trim('/') ?? "" : "";
        if (key.Length < 10) { SayPhone("Paste the https://api.day.app/… link from the Bark app."); return; }
        Prefs.Now.BarkKey = key;
        Prefs.Now.Save();
        BarkLink = "";
        SayPhone("iPhone saved. Press Test alarm.");
    });

    public Command SetupPhone => new(_ =>
    {
        if (Topic.Length == 0) { Prefs.Now.PhoneTopic = "axiom-" + RandomNumberGenerator.GetHexString(24, true); Prefs.Now.Save(); }
        Clipboard.SetText(Topic);
        SayPhone("Code copied. In the ntfy app, press + and enter it, then press Test alarm.");
    });
    public Command TestPhone => new(async _ => { if (Topic.Length == 0 && Prefs.Now.BarkKey.Length == 0) SayPhone("Set up your phone first."); else await Phone("Test alarm", true); });
    public Command RemovePhone => new(_ => { Prefs.Now.PhoneTopic = ""; Prefs.Now.BarkKey = ""; Prefs.Now.Save(); SayPhone("Phone alarm is off."); });

    public int Sensitivity { get; set; } = 50;
    Detector? _detector;
    public string Alert { get; private set; } = "Nothing detected yet";
    public string Status { get; private set; } = "Not listening.";
    public string History { get; private set; } = "";
    void Notify() => PropertyChanged?.Invoke(this, new(""));

    public Command Start => new(_ =>
    {
        if (_capture != null) return;
        _detector = new Detector { Offset = (50 - Sensitivity) / 500.0 };
        var heard = _detector;
        heard.Heard += (kind, score) =>
        {
            var audio = heard.Recording();
            Application.Current.Dispatcher.BeginInvoke(() => Show(kind, score, audio));
        };
        var capture = new WasapiLoopbackCapture();
        var format = capture.WaveFormat;
        var detector = _detector;
        double position = 0, ratio = format.SampleRate / 48000.0;
        float last = 0;
        capture.DataAvailable += (_, e) =>
        {
            for (var i = 0; i + format.BlockAlign <= e.BytesRecorded; i += format.BlockAlign)
            {
                float mix = 0;
                for (var c = 0; c < format.Channels; c++) mix += BitConverter.ToSingle(e.Buffer, i + c * 4);
                mix /= format.Channels;
                // Resample to the rate of the sample clips.
                for (; position < 1; position += ratio) detector.Feed(last + (mix - last) * (float)position);
                position -= 1;
                last = mix;
            }
        };
        capture.StartRecording();
        _capture = capture;
        Application.Current.Exit += (_, _) => capture.Dispose();
        Status = "Listening to your PC’s sound output.";
        Notify();
    });

    public Command Stop => new(_ =>
    {
        _capture?.Dispose();
        _capture = null;
        Status = "Not listening.";
        Notify();
    });

    void Show(int kind, double score, byte[] audio)
    {
        var (file, alert, _) = Detector.Kinds[kind];
        if (_capture == null || DateTime.Now < _muteUntil || !Has(file.Split('_')[0])) return;
        try { Directory.CreateDirectory(Prefs.Dir); File.WriteAllBytes(LastFile, audio); } catch (IOException) { }
        _ = Send(alert, false, audio);
        _ = Phone(alert);
        _ = Call(alert);
        Alert = alert;
        History = string.Join("\n", $"{DateTime.Now:T}  {alert}  ({score:P0} match)\n{History}".Split('\n').Take(8));
        Notify();
        _popup?.Close();
        if (!Prefs.Now.RaidPopup) return;
        var popup = new Window
        {
            Style = new Style(typeof(Window)), WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            Topmost = true, ShowActivated = false, ShowInTaskbar = false, SizeToContent = SizeToContent.WidthAndHeight,
            Content = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(235, 176, 14, 38)), BorderBrush = Brushes.White, BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(14), Padding = new Thickness(32, 16, 32, 16),
                Child = new TextBlock { Text = "🚨 " + alert, Foreground = Brushes.White, FontSize = 26, FontWeight = FontWeights.Bold },
            },
        };
        popup.Loaded += (_, _) => { popup.Left = (SystemParameters.PrimaryScreenWidth - popup.ActualWidth) / 2; popup.Top = 40; };
        popup.Show();
        _popup = popup;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        timer.Tick += (_, _) => { timer.Stop(); popup.Close(); };
        timer.Start();
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}

