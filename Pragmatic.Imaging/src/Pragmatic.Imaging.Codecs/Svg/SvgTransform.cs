using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Svg;

/// <summary>
///     A <c>transform</c> list, each function applied after the one to its right: <c>matrix</c>, <c>translate</c>,
///     <c>scale</c>, <c>rotate</c> (about a point when one is given), <c>skewX</c>, <c>skewY</c>. A list that does not
///     parse is the identity, as an invalid attribute is ignored.
/// </summary>
internal static class SvgTransform
{
    public static Matrix3x2 Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return Matrix3x2.Identity;

        var scanner = new SvgScanner(text);
        var result = Matrix3x2.Identity;
        Span<float> values = stackalloc float[6];
        scanner.SkipSpaces();
        while (!scanner.AtEnd)
        {
            var name = scanner.Word();
            if (name.Length == 0 || !scanner.TrySkip('('))
                return Matrix3x2.Identity;
            var count = 0;
            scanner.SkipSpaces();
            while (count < values.Length && scanner.TryNumber(out var value))
            {
                values[count++] = value;
                // The CSS transform property writes units: rotate(45deg), translate(10px).
                var unit = scanner.Word();
                if (unit.Length > 0 && !unit.SequenceEqual("deg") && !unit.SequenceEqual("px"))
                    return Matrix3x2.Identity;
                scanner.SkipSeparator();
            }

            if (!scanner.TrySkip(')'))
                return Matrix3x2.Identity;
            if (Function(name, values[..count]) is not { } matrix)
                return Matrix3x2.Identity;
            // The list reads left to right as nested coordinate systems: the leftmost is outermost.
            result = matrix * result;
            scanner.SkipSeparator();
        }

        return result;
    }

    private static Matrix3x2? Function(ReadOnlySpan<char> name, ReadOnlySpan<float> v)
    {
        switch (name)
        {
            case "matrix" when v.Length == 6:
                return new Matrix3x2(v[0], v[1], v[2], v[3], v[4], v[5]);
            case "translate" when v.Length is 1 or 2:
                return Matrix3x2.CreateTranslation(v[0], v.Length == 2 ? v[1] : 0);
            case "scale" when v.Length is 1 or 2:
                return Matrix3x2.CreateScale(v[0], v.Length == 2 ? v[1] : v[0]);
            case "rotate" when v.Length is 1 or 3:
            {
                var radians = v[0] * MathF.PI / 180;
                return v.Length == 3
                    ? Matrix3x2.CreateRotation(radians, new Vector2(v[1], v[2]))
                    : Matrix3x2.CreateRotation(radians);
            }

            case "skewX" when v.Length == 1:
                return new Matrix3x2(1, 0, MathF.Tan(v[0] * MathF.PI / 180), 1, 0, 0);
            case "skewY" when v.Length == 1:
                return new Matrix3x2(1, MathF.Tan(v[0] * MathF.PI / 180), 0, 1, 0, 0);
            default:
                return null;
        }
    }
}
