using System.Globalization;

namespace Pragmatic.Pdf.Forms;

/// <summary>
///     What a field's default appearance string (<c>/DA</c>, ISO 32000-1 §12.7.3.3) asks for: the text size, 0 for sized to
///     the box, and the colour (gray, RGB or CMYK, held as RGB from 0 to 1). The font it names is not used: the value is drawn
///     in an embedded font.
/// </summary>
internal readonly record struct DefaultAppearance(double Size, double R, double G, double B)
{
    public static DefaultAppearance Parse(string? da)
    {
        var result = new DefaultAppearance(0, 0, 0, 0);
        if (da is null)
            return result;
        var tokens = da.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < tokens.Length; i++)
        {
            switch (tokens[i])
            {
                case "Tf" when i >= 1 && Number(tokens[i - 1]) is { } s:
                    result = result with { Size = s is >= 0 and <= 1000 ? s : 0 };
                    break;
                case "g" when i >= 1 && Number(tokens[i - 1]) is { } gray:
                    result = result with { R = Unit(gray), G = Unit(gray), B = Unit(gray) };
                    break;
                case "rg" when i >= 3 && Number(tokens[i - 3]) is { } r && Number(tokens[i - 2]) is { } g && Number(tokens[i - 1]) is { } b:
                    result = result with { R = Unit(r), G = Unit(g), B = Unit(b) };
                    break;
                case "k" when i >= 4 && Number(tokens[i - 4]) is { } c && Number(tokens[i - 3]) is { } m && Number(tokens[i - 2]) is { } y && Number(tokens[i - 1]) is { } k:
                    result = result with { R = Unit((1 - c) * (1 - k)), G = Unit((1 - m) * (1 - k)), B = Unit((1 - y) * (1 - k)) };
                    break;
            }
        }

        return result;
    }

    private static double? Number(string token)
        => double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) ? value : null;

    private static double Unit(double value) => Math.Clamp(value, 0, 1);
}
