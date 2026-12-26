using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using MediaColor = System.Windows.Media.Color;

namespace TempDesk.Services.Settings;

internal static class AccentColors
{
    public const string Default = "#235DDC";
    public const string SystemAccent = "system";

    public static readonly (string Id, string NameKey)[] Presets =
    [
        (SystemAccent, "AccentSystem"),
        (Default, "AccentBlue"),
        ("#4F46E5", "AccentIndigo"),
        ("#7C3AED", "AccentViolet"),
        ("#DB2777", "AccentPink"),
        ("#DC2626", "AccentRed"),
        ("#EA580C", "AccentOrange"),
        ("#0F766E", "AccentTeal"),
        ("#15803D", "AccentGreen")
    ];

    public static bool IsKnown(string? value) => TryCanonical(value, out _);

    public static string Canonical(string? value) =>
        TryCanonical(value, out string accent) ? accent : throw new ArgumentException("Укажите акцентный цвет как #RRGGBB или system.");

    public static bool TryCanonical(string? value, out string accent)
    {
        accent = Default;
        if (string.IsNullOrWhiteSpace(value))
            return false;
        string text = value.Trim();
        if (text.Equals(SystemAccent, StringComparison.OrdinalIgnoreCase))
        {
            accent = SystemAccent;
            return true;
        }
        if (text.Length == 6)
            text = "#" + text;
        if (text[0] != '#' || text.Length != 7)
            return false;
        if (!byte.TryParse(text.AsSpan(1, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out _) ||
            !byte.TryParse(text.AsSpan(3, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out _) ||
            !byte.TryParse(text.AsSpan(5, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out _))
            return false;
        accent = text.ToUpperInvariant();
        return true;
    }

    public static MediaColor Resolve(string accent)
    {
        string canonical = Canonical(accent);
        return canonical == SystemAccent ? ReadSystem() : Parse(canonical);
    }

    public static string Hex(MediaColor color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    public static void Apply(ResourceDictionary palette, bool dark, string accent)
    {
        MediaColor seed = Resolve(accent);
        if (seed == Parse(Default))
            return;

        MediaColor white = Colors.White;
        MediaColor canvas = dark ? Rgb(0x21, 0x25, 0x2E) : Rgb(0xF5, 0xF7, 0xFB);
        MediaColor surface = dark ? Rgb(0x21, 0x25, 0x2E) : white;
        MediaColor primary = dark ? Lift(seed, 0.08) : seed;
        primary = EnsureContrast(primary, white, 4.5, darken: true);
        MediaColor text = EnsureContrast(dark ? Lift(seed, 0.28) : seed, canvas, 4.5, darken: !dark);
        MediaColor hover = dark ? Lift(primary, 0.12) : Shade(primary, 0.12);
        MediaColor down = Shade(primary, dark ? 0.10 : 0.22);

        Set(palette, "AccentBrush", text);
        Set(palette, "PrimaryBrush", primary);
        Set(palette, "PrimaryHoverBrush", hover);
        Set(palette, "PrimaryDownBrush", down);
        Set(palette, "SoftBrush", Mix(surface, seed, dark ? 0.34 : 0.12));
        Set(palette, "SelectedBrush", Mix(surface, seed, dark ? 0.42 : 0.16));
        Set(palette, "AccentLineBrush", Mix(surface, seed, dark ? 0.55 : 0.38));
        PaintArt(palette, dark, primary, seed);
        PaintFiles(palette, primary);
    }

    private static void PaintArt(ResourceDictionary palette, bool dark, MediaColor primary, MediaColor seed)
    {
        MediaColor paper = dark ? Rgb(0x2A, 0x31, 0x3E) : Colors.White;
        SetColor(palette, "ArtLightColor", Lift(primary, 0.22));
        SetColor(palette, "ArtGlowColor", Lift(primary, 0.34));
        SetColor(palette, "ArtDeepColor", Shade(primary, 0.22));
        SetColor(palette, "ArtColor", primary);
        Set(palette, "ArtBrush", primary);
        Set(palette, "ArtMidBrush", Lift(primary, 0.12));
        Set(palette, "ArtBoltBrush", Shade(primary, 0.08));
        Set(palette, "ArtPaleBrush", Mix(paper, seed, dark ? 0.42 : 0.28));
        Set(palette, "ArtPaperBrush", Mix(paper, seed, dark ? 0.18 : 0.08));
        Set(palette, "ArtPaperLineBrush", Mix(paper, seed, dark ? 0.48 : 0.36));
        Set(palette, "ArtStrokeBrush", Mix(paper, seed, dark ? 0.52 : 0.40));
        Set(palette, "ArtSoftStrokeBrush", Mix(paper, seed, dark ? 0.46 : 0.34));
        Set(palette, "ArtFoldBrush", Mix(paper, seed, dark ? 0.30 : 0.18));
        MediaColor shadow = Shade(primary, 0.15);
        Set(palette, "ArtShadowBrush", MediaColor.FromArgb(0x19, shadow.R, shadow.G, shadow.B));
    }

    private static void PaintFiles(ResourceDictionary palette, MediaColor primary)
    {
        foreach (string key in new[]
        {
            "FileExcelBrush", "FileWordBrush", "FileJsonBrush", "FileImageBrush",
            "FilePdfBrush", "FileMdBrush", "FileTextBrush"
        })
            Set(palette, key, primary);
    }

    private static MediaColor ReadSystem()
    {
        try
        {
            if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM", "AccentColor", null) is int packed)
            {
                uint value = unchecked((uint)packed);
                return Rgb((byte)(value & 0xFF), (byte)((value >> 8) & 0xFF), (byte)((value >> 16) & 0xFF));
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException) { }
        return Parse(Default);
    }

    private static MediaColor Parse(string hex) =>
        Rgb(Convert.ToByte(hex[1..3], 16), Convert.ToByte(hex[3..5], 16), Convert.ToByte(hex[5..7], 16));

    private static void Set(ResourceDictionary palette, string key, MediaColor color)
    {
        if (palette[key] is SolidColorBrush brush && !brush.IsFrozen)
            brush.Color = color;
        else
            palette[key] = new SolidColorBrush(color);
    }

    private static void SetColor(ResourceDictionary palette, string key, MediaColor color) =>
        palette[key] = color;

    private static MediaColor EnsureContrast(MediaColor color, MediaColor background, double minimum, bool darken)
    {
        MediaColor current = color;
        for (int i = 0; i < 16 && Contrast(current, background) < minimum; i++)
            current = darken ? Shade(current, 0.08) : Lift(current, 0.08);
        return current;
    }

    private static double Contrast(MediaColor a, MediaColor b)
    {
        double first = Luminance(a), second = Luminance(b);
        double lighter = Math.Max(first, second), darker = Math.Min(first, second);
        return (lighter + 0.05) / (darker + 0.05);
    }

    private static double Luminance(MediaColor color) =>
        0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);

    private static double Linear(byte channel)
    {
        double value = channel / 255.0;
        return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }

    private static MediaColor Mix(MediaColor from, MediaColor to, double amount) =>
        Rgb(Channel(from.R, to.R, amount), Channel(from.G, to.G, amount), Channel(from.B, to.B, amount));

    private static MediaColor Shade(MediaColor color, double amount) => Mix(color, Colors.Black, amount);
    private static MediaColor Lift(MediaColor color, double amount) => Mix(color, Colors.White, amount);
    private static byte Channel(byte from, byte to, double amount) =>
        (byte)Math.Clamp(Math.Round(from + (to - from) * amount), 0, 255);
    private static MediaColor Rgb(byte r, byte g, byte b) => MediaColor.FromRgb(r, g, b);
}
