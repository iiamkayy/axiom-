using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace AxiomOptimizer;

public class Knob(string name, int min, int max, int def, Action changed) : INotifyPropertyChanged
{
    int _value = def;
    public string Name => name;
    public int Min => min;
    public int Max => max;
    public int Default => def;
    public string Text => name == "Gamma" ? (_value / 100.0).ToString("0.00") : _value.ToString();
    public int Value
    {
        get => _value;
        set { if (_value == value) return; _value = value; PropertyChanged?.Invoke(this, new(nameof(Value))); PropertyChanged?.Invoke(this, new(nameof(Text))); changed(); }
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}

public class DisplayViewModel : PageViewModel, INotifyPropertyChanged
{
    [DllImport("gdi32", CharSet = CharSet.Unicode)] static extern IntPtr CreateDC(string? driver, string device, string? output, IntPtr init);
    [DllImport("gdi32")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32")] static extern bool GetDeviceGammaRamp(IntPtr dc, [Out] ushort[] ramp);
    [DllImport("gdi32")] static extern bool SetDeviceGammaRamp(IntPtr dc, ushort[] ramp);
    [DllImport("Magnification")] static extern bool MagInitialize();
    [DllImport("Magnification")] static extern bool MagSetFullscreenColorEffect(float[] matrix);

    readonly Dictionary<string, ushort[]> _original = new();
    readonly bool _mag;
    BitmapSource _image = TestImage();
    bool _enabled, _loading;
    int _split = 480;
    string _display = "";

    public DisplayViewModel() : base("Look", "Display", "M12,3 A9,9 0 1 1 11.9,3 Z M12,3 A9,9 0 0 1 12,21", "", 0)
    {
        for (var i = 1; i <= 8; i++)
        {
            var name = $@"\\.\DISPLAY{i}";
            var ramp = new ushort[768];
            if (!OnDisplay(name, dc => GetDeviceGammaRamp(dc, ramp))) continue;
            // Crash recovery: a saved ramp means the last session did not restore it.
            if (Store.Originals.GetValueOrDefault("ramp|" + name) is { } saved)
            {
                Buffer.BlockCopy(Convert.FromBase64String(saved), 0, ramp, 0, 1536);
                if (OnDisplay(name, dc => SetDeviceGammaRamp(dc, ramp))) { Store.Originals.Remove("ramp|" + name); Store.Save(); }
            }
            _original[name] = ramp;
        }
        _display = _original.Keys.FirstOrDefault() ?? "";
        _mag = MagInitialize();
        Knobs =
        [
            new("Hue", -180, 180, 0, Update), new("Saturation", 0, 350, 100, Update), new("Temperature", -50, 50, 0, Update),
            new("Red", 20, 180, 100, Update), new("Green", 20, 180, 100, Update), new("Blue", 20, 180, 100, Update),
            new("Brightness", -20, 20, 0, Update), new("Contrast", 70, 130, 100, Update), new("Gamma", 60, 300, 100, Update),
            new("Vibrance", 0, 250, 100, Update), new("DarkHue", 0, 359, 120, Update), new("Darken", 0, 100, 0, Update),
        ];
        Vibrance.Set(null);
        Application.Current.Exit += (_, _) => Enabled = false;
        Render();
    }

    public Knob[] Knobs { get; }
    Knob[]? _color, _tone;
    Dictionary<string, string>? _items;
    public Knob[] ColorKnobs => _color ??= Knobs.Where(k => k.Name is not ("Brightness" or "Contrast" or "Gamma" or "DarkHue" or "Darken")).ToArray();
    public Knob[] ToneKnobs => _tone ??= Knobs.Where(k => k.Name is "Brightness" or "Contrast" or "Gamma").ToArray();
    public Dictionary<string, string> DisplayItems => _items ??= _original.Keys.ToDictionary(k => k, k => "Display " + k[^1]);
    public Knob HueKnob => Knobs[0];
    public Knob DarkHue => Knobs[10];
    public Knob Darken => Knobs[11];
    public Thickness Handle => new(Math.Max(0, Split - 18), 0, 0, 0);
    public record Card(string Name, string Note, string A, string B);
    public Card[] Cards { get; } =
    [
        new("Stock", "How the game ships", "#777777", "#BBBBBB"), new("Vivid Pop", "Brighter, still natural", "#1FA35B", "#FFB02E"), new("Neon", "Loud color", "#FF2BD6", "#19E6FF"), new("Golden Hour", "Warm and soft", "#FF8A3D", "#FFD27A"), new("Ice", "Cool and crisp", "#3D7BFF", "#BFF3FF"), new("Cinematic", "Deeper contrast", "#1B2A38", "#C79A6B"), new("Serene", "Gentle and calm", "#7FB8A4", "#E9D8C4"), new("Night visibility", "Lifts dark areas", "#2A3550", "#9FD0A0"),
    ];
    public string[] Displays => _original.Keys.ToArray();
    public string Status { get; private set; } = "Off. Drag the line to preview before turning it on.";
    public BitmapSource Before => _image;
    public BitmapSource? After { get; private set; }
    public double Width => _image.PixelWidth;
    public double Height => _image.PixelHeight;
    public Geometry Clip => new RectangleGeometry(new Rect(Split, 0, Math.Max(0, Width - Split), Height));
    public Geometry Rounded => new RectangleGeometry(new Rect(0, 0, Width, Height), 18, 18);
    public Thickness Line => new(Split, 0, 0, 0);
    public int Split { get => _split; set { _split = value; Notify(); } }
    public string Display { get => _display; set { if (value == null || value == _display) return; RestoreRamp(); _display = value; Update(); } }
    public bool Enabled
    {
        get => _enabled;
        set { if (value == _enabled) return; _enabled = value; if (value) Update(); else { RestoreRamp(); Vibrance.Set(null); SetMatrix(Identity()); Status = "Off. Original colors restored."; Render(); } }
    }

    public Command Preset => new(p =>
    {
        // hue, saturation, temperature, red, green, blue, brightness, contrast, gamma, vibrance
        int[] v = (string)p! switch
        {
            "Vivid Pop" => [0, 135, 0, 100, 100, 100, 0, 106, 100, 160],
            "Neon" => [0, 180, -5, 105, 100, 110, 0, 112, 100, 220],
            "Golden Hour" => [0, 125, 25, 106, 100, 92, 1, 104, 105, 140],
            "Ice" => [0, 120, -25, 94, 100, 110, 0, 106, 100, 135],
            "Cinematic" => [0, 90, 8, 102, 100, 96, -2, 112, 95, 110],
            "Serene" => [0, 112, 10, 100, 102, 98, 2, 94, 110, 125],
            "Night visibility" => [0, 110, 0, 100, 100, 100, 4, 96, 150, 130],
            _ => Knobs.Select(k => k.Default).ToArray(),
        };
        _loading = true;
        for (var i = 0; i < v.Length; i++) Knobs[i].Value = v[i];
        _loading = false;
        Update();
    });

    public Command LoadImage => new(_ =>
    {
        var dialog = new OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp" };
        if (dialog.ShowDialog() != true) return;
        var source = new BitmapImage(new Uri(dialog.FileName));
        var scaled = new TransformedBitmap(source, new ScaleTransform(960.0 / source.PixelWidth, 960.0 / source.PixelWidth));
        // Center-crop tall pictures to the wide preview box.
        var tall = Math.Min(scaled.PixelHeight, 420);
        var cropped = new CroppedBitmap(scaled, new Int32Rect(0, (scaled.PixelHeight - tall) / 2, scaled.PixelWidth, tall));
        var bgra = new FormatConvertedBitmap(cropped, PixelFormats.Bgra32, null, 0);
        var px = new byte[bgra.PixelWidth * bgra.PixelHeight * 4];
        bgra.CopyPixels(px, bgra.PixelWidth * 4, 0);
        _image = Make(px, bgra.PixelWidth, bgra.PixelHeight);
        _split = bgra.PixelWidth / 2;
        Render();
    });

    public void Apply(Dictionary<string, int> values)
    {
        _loading = true;
        foreach (var k in Knobs) k.Value = values.TryGetValue(k.Name, out var v) ? Math.Clamp(v, k.Min, k.Max) : k.Default;
        _loading = false;
        _enabled = true;
        Update();
    }

    static bool OnDisplay(string name, Func<IntPtr, bool> run)
    {
        var dc = CreateDC(null, name, null, IntPtr.Zero);
        if (dc == IntPtr.Zero) return false;
        try { return run(dc); } finally { DeleteDC(dc); }
    }

    void RestoreRamp()
    {
        if (!Store.Originals.ContainsKey("ramp|" + _display)) return;
        if (OnDisplay(_display, dc => SetDeviceGammaRamp(dc, _original[_display]))) { Store.Originals.Remove("ramp|" + _display); Store.Save(); }
    }

    int V(int i) => Knobs[i].Value;

    // Per-channel curve: temperature, RGB, brightness, contrast, gamma.
    double Curve(int c, double x)
    {
        var t = V(2) / 50.0;
        var warm = c == 0 ? 1 - 0.25 * Math.Max(0, -t) : c == 1 ? 1 - 0.08 * Math.Abs(t) : 1 - 0.25 * Math.Max(0, t);
        x = (Math.Pow(x, 100.0 / V(8)) - 0.5) * V(7) / 100.0 + 0.5;
        return Math.Clamp(x * V(3 + c) / 100.0 * warm + V(6) / 100.0, 0, 1);
    }

    static float[] Identity() { var m = new float[25]; for (var i = 0; i < 5; i++) m[i * 6] = 1; return m; }

    // Hue and saturation as the row-vector matrix Windows expects.
    float[] Matrix()
    {
        double c = Math.Cos(V(0) * Math.PI / 180), s = Math.Sin(V(0) * Math.PI / 180), sat = V(1) / 100.0;
        double[,] h =
        {
            { .213 + c * .787 - s * .213, .715 - c * .715 - s * .715, .072 - c * .072 + s * .928 },
            { .213 - c * .213 + s * .143, .715 + c * .285 + s * .140, .072 - c * .072 - s * .283 },
            { .213 - c * .213 - s * .787, .715 - c * .715 + s * .715, .072 + c * .928 + s * .072 },
        };
        double[] w = [.2126, .7152, .0722];
        var m = Identity();
        for (var o = 0; o < 3; o++)
            for (var i = 0; i < 3; i++)
            {
                double sum = 0;
                for (var k = 0; k < 3; k++) sum += h[o, k] * ((1 - sat) * w[i] + (k == i ? sat : 0));
                m[i * 5 + o] = (float)sum;
            }
        // Darken one colour: greys stay the same because the direction sums to zero.
        var hue = V(10) / 60.0;
        double[] pure = new[] { 5.0, 3.0, 1.0 }.Select(n => { var k = (n + hue) % 6; return 1 - Math.Clamp(Math.Min(k, 4 - k), 0, 1); }).ToArray();
        var mean = pure.Average();
        var scale = pure.Sum(x => (x - mean) * x);
        for (var i = 0; i < 3; i++)
        {
            var amount = V(11) / 100.0 * Enumerable.Range(0, 3).Sum(j => m[i * 5 + j] * (pure[j] - mean) / scale);
            for (var o = 0; o < 3; o++) m[i * 5 + o] -= (float)amount;
        }
        return m;
    }

    bool SetMatrix(float[] m) => _mag && MagSetFullscreenColorEffect(m);

    void Update()
    {
        if (_loading) return;
        if (_enabled)
        {
            var rampOk = false;
            if (_original.TryGetValue(_display, out var original))
            {
                var ramp = new ushort[768];
                for (var c = 0; c < 3; c++)
                    for (var i = 0; i < 256; i++) ramp[c * 256 + i] = original[c * 256 + (int)Math.Round(Curve(c, i / 255.0) * 255)];
                var bytes = new byte[1536];
                Buffer.BlockCopy(original, 0, bytes, 0, 1536);
                Store.Originals.TryAdd("ramp|" + _display, Convert.ToBase64String(bytes));
                Store.Save();
                rampOk = OnDisplay(_display, dc => SetDeviceGammaRamp(dc, ramp));
            }
            var matrixOk = SetMatrix(Matrix());
            Status = (rampOk ? "Tone applied to this display. " : "Windows rejected the tone change (Windows limits extreme values; try smaller ones or turn HDR off). ")
                + (Vibrance.Set(V(9)) ? "Vibrance applied. " : "Vibrance needs an NVIDIA display. ")
                + (matrixOk ? "Hue and saturation apply to every screen." : "Hue and saturation are not available.");
        }
        Render();
    }

    // While on, Windows already filters this window, so the preview is left unprocessed.
    void Render()
    {
        var w = _image.PixelWidth;
        var px = new byte[w * _image.PixelHeight * 4];
        _image.CopyPixels(px, w * 4, 0);
        if (!_enabled)
        {
            var m = Matrix();
            var curve = new byte[3][];
            for (var c = 0; c < 3; c++) curve[c] = Enumerable.Range(0, 256).Select(i => (byte)(Curve(c, i / 255.0) * 255)).ToArray();
            for (var p = 0; p < px.Length; p += 4)
            {
                double r = px[p + 2], g = px[p + 1], b = px[p];
                for (var o = 0; o < 3; o++)
                    px[p + 2 - o] = curve[o][(int)Math.Clamp(r * m[o] + g * m[5 + o] + b * m[10 + o], 0, 255)];
            }
        }
        After = Make(px, w, _image.PixelHeight);
        Notify();
    }

    static BitmapSource Make(byte[] px, int w, int h) => BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);

    static BitmapSource TestImage()
    {
        var source = new FormatConvertedBitmap(new BitmapImage(new Uri("pack://application:,,,/Assets/preview.png")), PixelFormats.Bgra32, null, 0);
        var px = new byte[source.PixelWidth * source.PixelHeight * 4];
        source.CopyPixels(px, source.PixelWidth * 4, 0);
        return Make(px, source.PixelWidth, source.PixelHeight);
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    void Notify() => PropertyChanged?.Invoke(this, new(""));
}
