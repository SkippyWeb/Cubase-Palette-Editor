using System.Globalization;
using System.Text.RegularExpressions;

namespace PaletteEditor.Core;

public readonly record struct Hsv(double H, double S, double V);

public static class ColorMath
{
    public static uint Rgb(int r, int g, int b) => 0xFF000000u | (uint)(r << 16) | (uint)(g << 8) | (uint)b;
    public static byte R(uint c) => (byte)(c >> 16);
    public static byte G(uint c) => (byte)(c >> 8);
    public static byte B(uint c) => (byte)c;
    public static string Hex(uint c) => "#" + (c & 0xFFFFFF).ToString("X6");

    public static bool TryParseHex(string? s, out uint argb)
    {
        argb = 0;
        s = s?.Trim().TrimStart('#') ?? "";
        if (s.Length == 3) s = string.Concat(s.Select(ch => $"{ch}{ch}"));
        if (s.Length != 6 || !uint.TryParse(s, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var v)) return false;
        argb = 0xFF000000u | v;
        return true;
    }

    /// <summary>H 0..360, S and V 0..1.</summary>
    public static Hsv ToHsv(uint c)
    {
        double r = R(c) / 255.0, g = G(c) / 255.0, b = B(c) / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), d = max - Math.Min(r, Math.Min(g, b));
        double h = 0;
        if (d > 0)
        {
            if (max == r) h = 60 * ((g - b) / d);
            else if (max == g) h = 60 * ((b - r) / d + 2);
            else h = 60 * ((r - g) / d + 4);
            if (h < 0) h += 360;
        }
        return new Hsv(h, max == 0 ? 0 : d / max, max);
    }

    public static uint FromHsv(Hsv c)
    {
        double h = ((c.H % 360) + 360) % 360 / 60, x = c.V * c.S;
        double m = c.V - x, y = x * (1 - Math.Abs(h % 2 - 1));
        var (r, g, b) = (int)h switch
        {
            0 => (x, y, 0.0), 1 => (y, x, 0.0), 2 => (0.0, x, y),
            3 => (0.0, y, x), 4 => (y, 0.0, x), _ => (x, 0.0, y),
        };
        static int To(double v) => (int)Math.Round(Math.Clamp(v, 0, 1) * 255);
        return Rgb(To(r + m), To(g + m), To(b + m));
    }

    // OKLab, used for blends and generated palettes so steps look even to the eye.
    public static (double L, double A, double B) ToOklab(uint c)
    {
        static double Lin(byte v) { double x = v / 255.0; return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
        double r = Lin(R(c)), g = Lin(G(c)), b = Lin(B(c));
        double l = Math.Cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
        double m = Math.Cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
        double s = Math.Cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
        return (0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s,
                1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s,
                0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s);
    }

    public static uint FromOklab(double L, double A, double B)
    {
        double l = L + 0.3963377774 * A + 0.2158037573 * B, m = L - 0.1055613458 * A - 0.0638541728 * B, s = L - 0.0894841775 * A - 1.2914855480 * B;
        l = l * l * l; m = m * m * m; s = s * s * s;
        static int To(double x)
        {
            x = Math.Clamp(x, 0, 1);
            return (int)Math.Round(255 * (x <= 0.0031308 ? 12.92 * x : 1.055 * Math.Pow(x, 1 / 2.4) - 0.055));
        }
        return Rgb(To(4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s),
                   To(-1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s),
                   To(-0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s));
    }

    public static uint Mix(uint a, uint b, double t)
    {
        if (t <= 0) return a;
        if (t >= 1) return b;
        var x = ToOklab(a); var y = ToOklab(b);
        return FromOklab(x.L + (y.L - x.L) * t, x.A + (y.A - x.A) * t, x.B + (y.B - x.B) * t);
    }

    public static bool IsLight(uint c) => 0.299 * R(c) + 0.587 * G(c) + 0.114 * B(c) > 140;
}

/// <summary>Colors travel over the clipboard as readable text: one "Name, tab, #RRGGBB" per line.</summary>
public static partial class ColorText
{
    [GeneratedRegex(@"#([0-9A-Fa-f]{6}|[0-9A-Fa-f]{3})\b")] private static partial Regex HexInLine();

    public static string Format(IEnumerable<ColorEntry> colors) =>
        string.Join("\r\n", colors.Select(c => c.Name.Replace('\t', ' ') + "\t" + ColorMath.Hex(c.Argb)));

    public static List<ColorEntry> Parse(string? text)
    {
        var list = new List<ColorEntry>();
        foreach (var line in (text ?? "").Split('\n'))
        {
            var t = line.TrimEnd('\r');
            var hits = HexInLine().Matches(t);
            if (hits.Count == 0)
            {
                if (ColorMath.TryParseHex(t, out var bare)) list.Add(ColorEntry.New(bare, "Color"));
                continue;
            }
            foreach (Match m in hits)
            {
                ColorMath.TryParseHex(m.Value, out var c);
                // Exactly our own format keeps the name untouched, including trailing spaces.
                string name = hits.Count > 1 ? "" : m.Index > 0 && t[m.Index - 1] == '\t' ? t[..(m.Index - 1)] : t.Remove(m.Index, m.Length).Trim(' ', '\t', ',', ';', ':', '"', '=');
                list.Add(ColorEntry.New(c, name.Length == 0 ? "Color" : name));
            }
        }
        return list;
    }
}
