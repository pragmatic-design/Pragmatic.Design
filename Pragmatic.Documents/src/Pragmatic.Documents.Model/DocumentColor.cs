using System.Globalization;

namespace Pragmatic.Documents.Model;

/// <summary>
///     A colour as the style properties write it (<see cref="NodeStyle.Color" /> and the others), read by the renderers:
///     <list type="bullet">
///         <item><c>#RRGGBB</c>, <c>RRGGBB</c>, <c>#RGB</c> or an OOXML highlight name (<c>yellow</c>, <c>darkBlue</c>): RGB;</item>
///         <item><c>cmyk(c, m, y, k)</c>, each ink from 0 to 1 or as a percentage (<c>cmyk(0, 91%, 76%, 0)</c>): process CMYK;</item>
///         <item>
///             <c>spot(name, tint, cmyk(c, m, y, k))</c>: a spot colour, its ink's name (in double quotes when it holds a
///             comma), the tint from 0 to 1 or as a percentage, and the CMYK that stands for the ink at full tint.
///         </item>
///     </list>
/// </summary>
/// <remarks>
///     A format that holds RGB only (DOCX, the screen) shows a CMYK or spot colour as <see cref="Red" />, <see cref="Green" />
///     and <see cref="Blue" />, converted without a profile: an approximation, not a proof.
/// </remarks>
public readonly record struct DocumentColor
{
    private DocumentColor(DocumentColorKind kind, double red, double green, double blue, double cyan, double magenta, double yellow, double black, string? spot, double tint)
    {
        Kind = kind;
        Red = red;
        Green = green;
        Blue = blue;
        Cyan = cyan;
        Magenta = magenta;
        Yellow = yellow;
        Black = black;
        SpotName = spot;
        Tint = tint;
    }

    public DocumentColorKind Kind { get; }

    /// <summary>The red, from 0 to 1: the colour's own, or the CMYK converted without a profile.</summary>
    public double Red { get; }

    /// <summary>The green, from 0 to 1.</summary>
    public double Green { get; }

    /// <summary>The blue, from 0 to 1.</summary>
    public double Blue { get; }

    /// <summary>The cyan, from 0 to 1: the colour's own, a spot's at full tint; 0 for RGB.</summary>
    public double Cyan { get; }

    /// <summary>The magenta, from 0 to 1.</summary>
    public double Magenta { get; }

    /// <summary>The yellow, from 0 to 1.</summary>
    public double Yellow { get; }

    /// <summary>The black, from 0 to 1.</summary>
    public double Black { get; }

    /// <summary>The ink's name for a spot colour; null otherwise.</summary>
    public string? SpotName { get; }

    /// <summary>The tint of a spot colour, from 0 to 1; 1 otherwise.</summary>
    public double Tint { get; }

    /// <summary>Black, as RGB.</summary>
    public static DocumentColor BlackRgb { get; } = FromRgb(0, 0, 0);

    /// <exception cref="ArgumentOutOfRangeException">A component is outside 0 to 1.</exception>
    public static DocumentColor FromRgb(double red, double green, double blue)
        => new(DocumentColorKind.Rgb, Unit(red), Unit(green), Unit(blue), 0, 0, 0, 0, null, 1);

    /// <exception cref="ArgumentOutOfRangeException">An ink is outside 0 to 1.</exception>
    public static DocumentColor FromCmyk(double cyan, double magenta, double yellow, double black)
    {
        var (r, g, b) = ToRgb(Unit(cyan), Unit(magenta), Unit(yellow), Unit(black), 1);
        return new DocumentColor(DocumentColorKind.Cmyk, r, g, b, cyan, magenta, yellow, black, null, 1);
    }

    /// <summary>A spot colour: the ink <paramref name="name" /> at <paramref name="tint" />, standing for the CMYK given at full tint.</summary>
    /// <exception cref="ArgumentException"><paramref name="name" /> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The tint or an ink is outside 0 to 1.</exception>
    public static DocumentColor FromSpot(string name, double tint, double cyan, double magenta, double yellow, double black)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var (r, g, b) = ToRgb(Unit(cyan), Unit(magenta), Unit(yellow), Unit(black), Unit(tint));
        return new DocumentColor(DocumentColorKind.Spot, r, g, b, cyan, magenta, yellow, black, name.Trim(), tint);
    }

    /// <summary>The colour written in one of the forms the type describes.</summary>
    /// <exception cref="FormatException"><paramref name="value" /> is none of them, or a component is outside 0 to 1.</exception>
    public static DocumentColor Parse(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return TryParse(value, out var color, out var reason) ? color : throw new FormatException($"'{value}' is not a colour: {reason}");
    }

    public static bool TryParse(string? value, out DocumentColor color) => TryParse(value, out color, out _);

    /// <summary><c>RRGGBB</c>, the colour's RGB as six hexadecimal digits, for a format that holds RGB only.</summary>
    public string ToRgbHex() => string.Create(CultureInfo.InvariantCulture, $"{Byte(Red):X2}{Byte(Green):X2}{Byte(Blue):X2}");

    private static int Byte(double unit) => (int)Math.Round(Math.Clamp(unit, 0, 1) * 255);

    private static double Unit(double value, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(value))] string? name = null)
        => value is >= 0 and <= 1 ? value : throw new ArgumentOutOfRangeException(name, value, "A colour component goes from 0 to 1.");

    private static bool TryParse(string? value, out DocumentColor color, out string reason)
    {
        color = default;
        reason = "expected #RRGGBB, RRGGBB, #RGB, a highlight name, cmyk(c, m, y, k) or spot(name, tint, cmyk(c, m, y, k)).";
        if (value is null)
            return false;
        var text = value.Trim();
        if (text.StartsWith("cmyk(", StringComparison.OrdinalIgnoreCase))
            return TryCmyk(text, out color, ref reason);
        if (text.StartsWith("spot(", StringComparison.OrdinalIgnoreCase))
            return TrySpot(text, out color, ref reason);

        if (text.StartsWith('#'))
            text = text[1..];
        if (HighlightNames.TryGetValue(text, out var named))
            text = named;
        if (text.Length == 3)
            text = string.Concat(text[0], text[0], text[1], text[1], text[2], text[2]);
        if (text.Length != 6 || !int.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var rgb))
            return false;
        color = FromRgb(((rgb >> 16) & 0xFF) / 255.0, ((rgb >> 8) & 0xFF) / 255.0, (rgb & 0xFF) / 255.0);
        return true;
    }

    private static bool TryCmyk(string text, out DocumentColor color, ref string reason)
    {
        color = default;
        if (!text.EndsWith(')'))
            return false;
        var parts = text[5..^1].Split(',');
        if (parts.Length != 4)
        {
            reason = "cmyk takes four inks.";
            return false;
        }

        Span<double> inks = stackalloc double[4];
        for (var i = 0; i < 4; i++)
        {
            if (!TryUnit(parts[i], out inks[i]))
            {
                reason = $"'{parts[i].Trim()}' is not an ink from 0 to 1 or 0% to 100%.";
                return false;
            }
        }

        color = FromCmyk(inks[0], inks[1], inks[2], inks[3]);
        return true;
    }

    private static bool TrySpot(string text, out DocumentColor color, ref string reason)
    {
        color = default;
        if (!text.EndsWith(')'))
            return false;
        var inner = text[5..^1].Trim();
        string name;
        int rest;
        if (inner.StartsWith('"'))
        {
            var close = inner.IndexOf('"', 1);
            if (close < 0)
                return false;
            name = inner[1..close];
            rest = inner.IndexOf(',', close);
        }
        else
        {
            rest = inner.IndexOf(',');
            name = rest < 0 ? inner : inner[..rest];
        }

        var tintEnd = rest < 0 ? -1 : inner.IndexOf(',', rest + 1);
        if (string.IsNullOrWhiteSpace(name) || rest < 0 || tintEnd < 0)
        {
            reason = "spot takes an ink's name, a tint and cmyk(c, m, y, k).";
            return false;
        }

        if (!TryUnit(inner[(rest + 1)..tintEnd], out var tint))
        {
            reason = $"'{inner[(rest + 1)..tintEnd].Trim()}' is not a tint from 0 to 1 or 0% to 100%.";
            return false;
        }

        if (!TryCmyk(inner[(tintEnd + 1)..].Trim(), out var alternate, ref reason))
            return false;
        color = FromSpot(name, tint, alternate.Cyan, alternate.Magenta, alternate.Yellow, alternate.Black);
        return true;
    }

    private static bool TryUnit(string text, out double unit)
    {
        var part = text.Trim();
        var percent = part.EndsWith('%');
        if (percent)
            part = part[..^1];
        if (!double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out unit))
            return false;
        if (percent)
            unit /= 100;
        return unit is >= 0 and <= 1;
    }

    // Without a profile: each ink takes its share of light away, black from all three.
    private static (double R, double G, double B) ToRgb(double c, double m, double y, double k, double tint)
        => ((1 - c * tint) * (1 - k * tint), (1 - m * tint) * (1 - k * tint), (1 - y * tint) * (1 - k * tint));

    private static readonly Dictionary<string, string> HighlightNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["black"] = "000000", ["blue"] = "0000FF", ["cyan"] = "00FFFF", ["green"] = "00FF00", ["magenta"] = "FF00FF",
        ["red"] = "FF0000", ["yellow"] = "FFFF00", ["white"] = "FFFFFF", ["darkBlue"] = "000080", ["darkCyan"] = "008080",
        ["darkGreen"] = "008000", ["darkMagenta"] = "800080", ["darkRed"] = "800000", ["darkYellow"] = "808000",
        ["darkGray"] = "808080", ["lightGray"] = "C0C0C0",
    };
}
