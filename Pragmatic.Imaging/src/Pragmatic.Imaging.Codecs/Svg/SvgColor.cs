using System.Globalization;

namespace Pragmatic.Imaging.Codecs.Svg;

/// <summary>
///     A colour as CSS writes it: a keyword, <c>#rgb</c>, <c>#rgba</c>, <c>#rrggbb</c>, <c>#rrggbbaa</c>,
///     <c>rgb()</c>/<c>rgba()</c> with numbers or percentages, <c>hsl()</c>/<c>hsla()</c>, or <c>transparent</c>.
///     <c>currentColor</c> is the caller's to resolve.
/// </summary>
internal readonly record struct SvgColor(byte R, byte G, byte B, float A = 1f)
{
    public static readonly SvgColor Black = new(0, 0, 0);

    public Rgba ToRgba(float opacity) => new(R, G, B, (byte)MathF.Round(Math.Clamp(A * opacity, 0, 1) * 255));

    public static SvgColor? Parse(ReadOnlySpan<char> text)
    {
        text = text.Trim();
        if (text.Length == 0)
            return null;
        if (text[0] == '#')
            return Hex(text[1..]);
        if (text.Equals("transparent", StringComparison.OrdinalIgnoreCase))
            return new SvgColor(0, 0, 0, 0);
        var open = text.IndexOf('(');
        if (open > 0 && text[^1] == ')')
        {
            var name = text[..open].Trim();
            var arguments = text[(open + 1)..^1];
            if (name.Equals("rgb", StringComparison.OrdinalIgnoreCase) || name.Equals("rgba", StringComparison.OrdinalIgnoreCase))
                return Rgb(arguments);
            if (name.Equals("hsl", StringComparison.OrdinalIgnoreCase) || name.Equals("hsla", StringComparison.OrdinalIgnoreCase))
                return Hsl(arguments);
            return null;
        }

        return SvgNamedColors.TryGet(text, out var rgb) ? new SvgColor((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb) : null;
    }

    private static SvgColor? Hex(ReadOnlySpan<char> hex)
    {
        foreach (var c in hex)
        {
            if (!char.IsAsciiHexDigit(c))
                return null;
        }

        switch (hex.Length)
        {
            case 3:
            case 4:
            {
                var r = Nibble(hex[0]) * 17;
                var g = Nibble(hex[1]) * 17;
                var b = Nibble(hex[2]) * 17;
                var a = hex.Length == 4 ? Nibble(hex[3]) * 17 / 255f : 1f;
                return new SvgColor((byte)r, (byte)g, (byte)b, a);
            }

            case 6:
            case 8:
            {
                var r = Nibble(hex[0]) * 16 + Nibble(hex[1]);
                var g = Nibble(hex[2]) * 16 + Nibble(hex[3]);
                var b = Nibble(hex[4]) * 16 + Nibble(hex[5]);
                var a = hex.Length == 8 ? (Nibble(hex[6]) * 16 + Nibble(hex[7])) / 255f : 1f;
                return new SvgColor((byte)r, (byte)g, (byte)b, a);
            }

            default:
                return null;
        }
    }

    private static int Nibble(char c) => c <= '9' ? c - '0' : (c | 0x20) - 'a' + 10;

    private static SvgColor? Rgb(ReadOnlySpan<char> arguments)
    {
        Span<float> values = stackalloc float[4];
        Span<bool> percent = stackalloc bool[4];
        var count = Arguments(arguments, values, percent);
        // The three channels are all numbers or all percentages: a mix is not a colour.
        if (count is not (3 or 4) || percent[0] != percent[1] || percent[1] != percent[2])
            return null;
        Span<byte> channels = stackalloc byte[3];
        for (var i = 0; i < 3; i++)
        {
            var value = percent[i] ? values[i] * 255 / 100 : values[i];
            channels[i] = (byte)Math.Clamp(MathF.Round(value), 0, 255);
        }

        return new SvgColor(channels[0], channels[1], channels[2], count == 4 ? Alpha(values[3], percent[3]) : 1f);
    }

    private static SvgColor? Hsl(ReadOnlySpan<char> arguments)
    {
        Span<float> values = stackalloc float[4];
        Span<bool> percent = stackalloc bool[4];
        var count = Arguments(arguments, values, percent);
        if (count is not (3 or 4))
            return null;
        var hue = (values[0] % 360 + 360) % 360 / 360;
        var saturation = Math.Clamp(values[1] / 100, 0, 1);
        var lightness = Math.Clamp(values[2] / 100, 0, 1);
        var t2 = lightness <= 0.5f ? lightness * (saturation + 1) : lightness + saturation - lightness * saturation;
        var t1 = lightness * 2 - t2;
        return new SvgColor(Channel(t1, t2, hue + 1f / 3), Channel(t1, t2, hue), Channel(t1, t2, hue - 1f / 3),
            count == 4 ? Alpha(values[3], percent[3]) : 1f);
    }

    private static byte Channel(float t1, float t2, float hue)
    {
        if (hue < 0)
            hue += 1;
        if (hue > 1)
            hue -= 1;
        var value = hue * 6 < 1 ? t1 + (t2 - t1) * hue * 6
            : hue * 2 < 1 ? t2
            : hue * 3 < 2 ? t1 + (t2 - t1) * (2f / 3 - hue) * 6
            : t1;
        return (byte)MathF.Round(Math.Clamp(value, 0, 1) * 255);
    }

    private static float Alpha(float value, bool percent) => Math.Clamp(percent ? value / 100 : value, 0, 1);

    // Numbers separated by commas or spaces (and an optional "/" before alpha), each a percentage or not.
    private static int Arguments(ReadOnlySpan<char> text, Span<float> values, Span<bool> percent)
    {
        var count = 0;
        var scanner = new SvgScanner(text);
        scanner.SkipSpaces();
        while (!scanner.AtEnd)
        {
            if (count == values.Length || !scanner.TryNumber(out var value))
                return -1;
            values[count] = value;
            percent[count] = scanner.TrySkip('%');
            count++;
            scanner.SkipSeparator();
            if (scanner.TrySkip('/'))
                scanner.SkipSpaces();
        }

        return count;
    }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"rgba({R},{G},{B},{A})");
}
