using Pragmatic.Imaging.Codecs.Drawing;

namespace Pragmatic.Imaging.Codecs.Svg;

/// <summary>
///     A layer's alpha scaled pixel by pixel by a coverage another image gives: its alpha, for a clip path or a mask of
///     type alpha, or its luminance times its alpha, for a mask of type luminance. Both images straight 8-bit RGBA, the
///     same size.
/// </summary>
internal static class SvgCoverage
{
    // The luminance of a straight sRGB colour, with the coefficients the references' renderer uses.
    private const float Red = 0.2125f;
    private const float Green = 0.7154f;
    private const float Blue = 0.0721f;

    public static void ByAlpha(PixelBuffer target, PixelBuffer coverage)
    {
        for (var y = 0; y < target.Height; y++)
        {
            var source = coverage.Row(y);
            var destination = target.Row(y);
            for (var x = 3; x < destination.Length; x += 4)
                destination[x] = Scale(destination[x], source[x] / 255f);
        }
    }

    /// <param name="target">The layer whose alpha is scaled.</param>
    /// <param name="coverage">The mask's content, drawn.</param>
    /// <param name="linear">True to take the luminance of the colours in linear RGB, as <c>color-interpolation="linearRGB"</c> asks.</param>
    public static void ByLuminance(PixelBuffer target, PixelBuffer coverage, bool linear)
    {
        for (var y = 0; y < target.Height; y++)
        {
            var source = coverage.Row(y);
            var destination = target.Row(y);
            for (var x = 0; x < destination.Length; x += 4)
            {
                var alpha = source[x + 3] / 255f;
                if (alpha <= 0)
                {
                    destination[x + 3] = 0;
                    continue;
                }

                var luminance = Red * Channel(source[x], linear) + Green * Channel(source[x + 1], linear) + Blue * Channel(source[x + 2], linear);
                destination[x + 3] = Scale(destination[x + 3], luminance * alpha);
            }
        }
    }

    /// <summary>Scales the layer's alpha by a clip mask's coverage, for a layer drawn without the clips it is laid over through.</summary>
    public static void ByMask(PixelBuffer target, ClipMask mask)
    {
        for (var y = 0; y < target.Height; y++)
        {
            var coverage = mask.Row(y);
            var destination = target.Row(y);
            for (var x = 0; x < coverage.Length; x++)
                destination[x * 4 + 3] = Scale(destination[x * 4 + 3], coverage[x] / 255f);
        }
    }

    /// <summary>Takes every pixel of the layer away: what a clip path or mask that covers nothing leaves.</summary>
    public static void None(PixelBuffer target) => target.Pixels.Clear();

    private static byte Scale(byte alpha, float coverage) => (byte)MathF.Round(alpha * Math.Clamp(coverage, 0, 1));

    private static float Channel(byte value, bool linear)
    {
        var c = value / 255f;
        if (!linear)
            return c;
        return c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
    }
}
