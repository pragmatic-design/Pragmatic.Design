namespace Pragmatic.Imaging.Codecs.Png;

/// <summary>
///     An APNG frame's pixel composed over the canvas with blend <c>OVER</c>: the PNG specification's "over" of straight
///     alpha, exact in integers and rounded to the nearest value. With a and A the frame's and the canvas's alpha in 0 to
///     1, the result's alpha is a + A(1 - a), and each colour (c a + C A (1 - a)) / that alpha.
/// </summary>
internal static class ApngBlend
{
    public static void Over(ReadOnlySpan<byte> source, Span<byte> target)
    {
        int sourceAlpha = source[3];
        if (sourceAlpha == 255)
        {
            source.CopyTo(target);
            return;
        }

        if (sourceAlpha == 0)
            return;

        // Everything scaled by 255 squared: the alpha's numerator, and each colour's over it.
        int targetAlpha = target[3];
        var alpha = sourceAlpha * 255 + targetAlpha * (255 - sourceAlpha);
        for (var c = 0; c < 3; c++)
        {
            var colour = source[c] * sourceAlpha * 255 + target[c] * targetAlpha * (255 - sourceAlpha);
            target[c] = (byte)((2 * colour + alpha) / (2 * alpha));
        }

        target[3] = (byte)((2 * alpha + 255) / 510);
    }
}
