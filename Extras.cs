using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace AxiomOptimizer;

// NVIDIA Digital Vibrance through NVAPI (undocumented entry points).
static class Vibrance
{
    [StructLayout(LayoutKind.Sequential)] struct Dvc { public int Version, Current, Min, Max; }
    [DllImport("nvapi64", CallingConvention = CallingConvention.Cdecl)] static extern IntPtr nvapi_QueryInterface(uint id);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Init();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Enum(int index, ref IntPtr handle);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Get(IntPtr display, int output, ref Dvc info);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int SetLevel(IntPtr display, int output, int level);
    static T F<T>(uint id) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(nvapi_QueryInterface(id));

    // value: 100 = your saved setting, 250 = driver maximum. null restores.
    public static bool Set(int? value)
    {
        try
        {
            if (F<Init>(0x0150E828)() != 0) return false;
            var any = false;
            var handle = IntPtr.Zero;
            for (var i = 0; F<Enum>(0x9ABDD40D)(i, ref handle) == 0; i++)
            {
                var info = new Dvc { Version = 16 | (1 << 16) };
                if (F<Get>(0x4085DE45)(handle, 0, ref info) != 0) continue;
                var key = "dvc|" + i;
                var saved = Store.Originals.GetValueOrDefault(key);
                if (value == null && saved == null) continue;
                var original = saved == null ? info.Current : int.Parse(saved);
                var level = value switch
                {
                    null => original,
                    >= 100 => original + (info.Max - original) * (value.Value - 100) / 150,
                    _ => info.Min + (original - info.Min) * value.Value / 100,
                };
                if (value != null) { Store.Originals.TryAdd(key, original.ToString()); Store.Save(); }
                if (F<SetLevel>(0x172409B4)(handle, 0, level) != 0) continue;
                if (value == null) { Store.Originals.Remove(key); Store.Save(); }
                any = true;
            }
            return any;
        }
        catch { return false; }
    }
}

public class CrosshairViewModel : PageViewModel, INotifyPropertyChanged
{
    [DllImport("user32")] static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32")] static extern int SetWindowLong(IntPtr h, int index, int value);
    [DllImport("user32")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint key);
    [DllImport("user32")] static extern bool UnregisterHotKey(IntPtr h, int id);

    string _design = "Cross", _color = "Lime";
    int _size = 12, _thick = 2, _gap = 4;
    bool _shown, _hotkey;
    Window? _overlay;

    public CrosshairViewModel() : base("Look", "Crosshair", "M12,2 V8 M12,16 V22 M2,12 H8 M16,12 H22", "", 0) =>
        ComponentDispatcher.ThreadPreprocessMessage += (ref MSG m, ref bool handled) =>
        {
            if (m.message == 0x0312 && (int)m.wParam == 1) { Shown = !Shown; handled = true; }
        };

    public record Preset(string Name, string Code);
    // Code: AXC1-design-color-size-thickness-gap. Approximations of pro styles.
    public Preset[] Presets { get; } =
    [
        new("donk style", "AXC1-0-3-6-2-2"), new("ZywOo style", "AXC1-0-1-9-2-4"), new("m0NESY style", "AXC1-0-1-7-2-2"),
        new("NiKo style", "AXC1-0-0-9-2-5"), new("s1mple style", "AXC1-0-0-7-2-2"), new("Tiny dot", "AXC1-1-0-4-4-0"),
        new("Dot and cross", "AXC1-3-5-10-2-4"), new("T shape", "AXC1-4-1-10-2-3"), new("Circle", "AXC1-2-5-8-2-0"),
    ];
    public Command UsePreset => new(p => Code = (string)p!);
    public string[] Designs { get; } = ["Cross", "Dot", "Circle", "Cross and dot", "T shape"];
    public string[] Colors { get; } = ["Lime", "Cyan", "Magenta", "Yellow", "Red", "White"];
    public string Design { get => _design; set { _design = value; Draw(); } }
    public string Color { get => _color; set { _color = value; Draw(); } }
    public int Size { get => _size; set { _size = Math.Clamp(value, 4, 40); Draw(); } }
    public int Thick { get => _thick; set { _thick = Math.Clamp(value, 1, 6); Draw(); } }
    public int Gap { get => _gap; set { _gap = Math.Clamp(value, 0, 15); Draw(); } }
    public bool Shown { get => _shown; set { _shown = value; Draw(); } }
    public string Status { get; private set; } = "Works over windowed and borderless games. Check your game’s rules on overlays.";
    public bool Hotkey
    {
        get => _hotkey;
        set
        {
            // 0x4007: Ctrl+Alt+Shift with key repeat ignored. 0x7A: F11.
            if (value) _hotkey = RegisterHotKey(IntPtr.Zero, 1, 0x4007, 0x7A);
            else { UnregisterHotKey(IntPtr.Zero, 1); _hotkey = false; }
            if (value && !_hotkey) Status = "Another app already uses that shortcut.";
            Draw();
        }
    }

    public Geometry Shape
    {
        get
        {
            int s = Size, a = 50 - s, b = 50 + s, l = 50 - Gap, r = 50 + Gap;
            var side = $"M{a},50 H{l} M{r},50 H{b} M50,{r} V{b}";
            var dot = "M49,50 A1,1 0 1 1 51,50 A1,1 0 1 1 49,50";
            return Geometry.Parse(Design switch
            {
                "Dot" => dot,
                "Circle" => $"M{a},50 A{s},{s} 0 1 1 {b},50 A{s},{s} 0 1 1 {a},50",
                "T shape" => side,
                "Cross and dot" => $"{side} M50,{a} V{l} {dot}",
                _ => $"{side} M50,{a} V{l}",
            });
        }
    }

    public string Code
    {
        get => $"AXC1-{Array.IndexOf(Designs, Design)}-{Array.IndexOf(Colors, Color)}-{Size}-{Thick}-{Gap}";
        set
        {
            var p = value.Trim().Split('-');
            if (p.Length is 4 or 6 && p[0] == "AXC1" && int.TryParse(p[1], out var d) && int.TryParse(p[2], out var c) && int.TryParse(p[3], out var s)
                && d >= 0 && d < Designs.Length && c >= 0 && c < Colors.Length)
            { (_design, _color) = (Designs[d], Colors[c]); if (p.Length == 6 && int.TryParse(p[4], out var t) && int.TryParse(p[5], out var g)) (_thick, _gap) = (Math.Clamp(t, 1, 6), Math.Clamp(g, 0, 15)); Size = s; }
            else { Status = "That is not an AXIOM crosshair code."; Draw(); }
        }
    }

    void Draw()
    {
        if (_shown && _overlay == null)
        {
            Application.Current.ShutdownMode = ShutdownMode.OnMainWindowClose;
            _overlay = new Window { Style = new Style(typeof(Window)), BorderThickness = new Thickness(0), ResizeMode = ResizeMode.NoResize, Width = 100, Height = 100, WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, Topmost = true, ShowInTaskbar = false, ShowActivated = false, IsHitTestVisible = false,
                Left = SystemParameters.PrimaryScreenWidth / 2 - 50, Top = SystemParameters.PrimaryScreenHeight / 2 - 50 };
            // Click-through, never focused, hidden from Alt+Tab.
            _overlay.SourceInitialized += (_, _) => { var h = new WindowInteropHelper(_overlay).Handle; SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x080800A0); };
            _overlay.Show();
        }
        if (_overlay != null && _shown)
            _overlay.Content = new System.Windows.Shapes.Path { Data = Shape, StrokeThickness = Thick, Stroke = (Brush)new BrushConverter().ConvertFromString(Color)! };
        if (!_shown) { _overlay?.Close(); _overlay = null; }
        PropertyChanged?.Invoke(this, new(""));
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}

