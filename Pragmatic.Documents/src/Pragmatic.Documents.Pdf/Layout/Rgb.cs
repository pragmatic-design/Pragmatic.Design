using System.Globalization;
using Pragmatic.Documents.Model;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>An RGB colour with components in 0..1.</summary>
internal readonly record struct Rgb(double R, double G, double B)
{
    public static readonly Rgb Black = new(0, 0, 0);

    /// <summary>Parses <c>#RRGGBB</c>, <c>RRGGBB</c>, <c>#RGB</c>, or an OOXML highlight name.</summary>
    public static Rgb Parse(string value)
    {
        var text = value.Trim();
        if (text.StartsWith('#'))
            text = text[1..];
        if (HighlightNames.TryGetValue(text, out var named))
            text = named;
        if (text.Length == 3)
            text = string.Concat(text[0], text[0], text[1], text[1], text[2], text[2]);
        if (text.Length != 6 || !int.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
            throw new PdfRenderException($"'{value}' is not a colour: expected #RRGGBB, RRGGBB, #RGB or a highlight name.");
        return new Rgb(((rgb >> 16) & 0xFF) / 255.0, ((rgb >> 8) & 0xFF) / 255.0, (rgb & 0xFF) / 255.0);
    }

    private static readonly Dictionary<string, string> HighlightNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["black"] = "000000", ["blue"] = "0000FF", ["cyan"] = "00FFFF", ["green"] = "00FF00", ["magenta"] = "FF00FF",
        ["red"] = "FF0000", ["yellow"] = "FFFF00", ["white"] = "FFFFFF", ["darkBlue"] = "000080", ["darkCyan"] = "008080",
        ["darkGreen"] = "008000", ["darkMagenta"] = "800080", ["darkRed"] = "800000", ["darkYellow"] = "808000",
        ["darkGray"] = "808080", ["lightGray"] = "C0C0C0",
    };
}
