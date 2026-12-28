using System.Windows;
using System.Windows.Media;

namespace AxiomOptimizer;

static class Theme
{
    public static readonly Dictionary<string, string> All = new()
    {
        ["Christmas Red"] = "#F0293F", ["Midnight Purple"] = "#8B5CF6", ["Ice Blue"] = "#2F9BFF",
        ["Emerald"] = "#14B87A", ["Sunset Orange"] = "#F5761A", ["Rose Pink"] = "#E8478B",
    };

    public static void Apply(string name)
    {
        var c = (Color)ColorConverter.ConvertFromString(All.GetValueOrDefault(name) ?? All["Christmas Red"]);
        // Darker or lighter shades of the one theme colour.
        Color Shade(double f, byte a = 255) => Color.FromArgb(a, (byte)(c.R * f), (byte)(c.G * f), (byte)(c.B * f));
        Color Light(double f) => Color.FromRgb((byte)(c.R + (255 - c.R) * f), (byte)(c.G + (255 - c.G) * f), (byte)(c.B + (255 - c.B) * f));
        var r = Application.Current.Resources;
        r["Bg"] = new LinearGradientBrush(Shade(.24), Shade(.07), 90);
        r["Side"] = new LinearGradientBrush(Shade(.2, 230), Shade(.08, 230), 45);
        r["CardBg"] = new LinearGradientBrush(Shade(.26, 204), Shade(.11, 204), 45);
        r["Line"] = new SolidColorBrush(Shade(.45));
        r["Muted"] = new SolidColorBrush(Light(.65));
        r["Accent"] = new LinearGradientBrush(Light(.1), Shade(.75), 45);
        r["Edge"] = new LinearGradientBrush(Color.FromArgb(153, c.R, c.G, c.B), Color.FromArgb(51, c.R, c.G, c.B), 90);
    }
}
