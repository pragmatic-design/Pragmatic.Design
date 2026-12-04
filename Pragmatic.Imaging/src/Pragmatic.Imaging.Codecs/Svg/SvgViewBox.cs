using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Svg;

/// <summary>
///     A <c>viewBox</c> and the <c>preserveAspectRatio</c> that fits it into a viewport: the transform from the box's user
///     units to the viewport's.
/// </summary>
internal readonly record struct SvgViewBox(float X, float Y, float Width, float Height)
{
    /// <summary>The four numbers of a <c>viewBox</c>; null when there are not four, or the size is not above zero.</summary>
    public static SvgViewBox? Parse(string? text)
    {
        if (text is null)
            return null;
        var scanner = new SvgScanner(text);
        Span<float> v = stackalloc float[4];
        for (var i = 0; i < 4; i++)
        {
            scanner.SkipSeparator();
            if (!scanner.TryNumber(out v[i]))
                return null;
        }

        scanner.SkipSpaces();
        return scanner.AtEnd && v[2] > 0 && v[3] > 0 ? new SvgViewBox(v[0], v[1], v[2], v[3]) : null;
    }

    /// <summary>The transform that fits this box into a viewport of <paramref name="width" /> by <paramref name="height" /> as <paramref name="aspect" /> says.</summary>
    public Matrix3x2 Fit(float width, float height, string? aspect)
    {
        var (alignX, alignY, slice) = ParseAspect(aspect);
        var sx = width / Width;
        var sy = height / Height;
        if (alignX < 0)
            return Matrix3x2.CreateTranslation(-X, -Y) * Matrix3x2.CreateScale(sx, sy);

        var scale = slice ? Math.Max(sx, sy) : Math.Min(sx, sy);
        var tx = (width - Width * scale) * alignX / 2;
        var ty = (height - Height * scale) * alignY / 2;
        return Matrix3x2.CreateTranslation(-X, -Y) * Matrix3x2.CreateScale(scale) * Matrix3x2.CreateTranslation(tx, ty);
    }

    // Each axis 0 (min), 1 (mid) or 2 (max); -1 for "none". The default is xMidYMid meet.
    private static (int X, int Y, bool Slice) ParseAspect(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return (1, 1, false);
        var words = text.Split([' ', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries);
        var i = words.Length > 0 && words[0] == "defer" ? 1 : 0;
        if (i >= words.Length)
            return (1, 1, false);
        var align = words[i];
        var slice = i + 1 < words.Length && words[i + 1] == "slice";
        if (align == "none")
            return (-1, -1, false);
        if (align.Length != 8 || align[0] != 'x' || align[4] != 'Y')
            return (1, 1, false);
        return (Axis(align.AsSpan(1, 3)), Axis(align.AsSpan(5, 3)), slice);
    }

    private static int Axis(ReadOnlySpan<char> word) => word switch
    {
        "Min" => 0,
        "Mid" => 1,
        "Max" => 2,
        _ => 1,
    };
}
