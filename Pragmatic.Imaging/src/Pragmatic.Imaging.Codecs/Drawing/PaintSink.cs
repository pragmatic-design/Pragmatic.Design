using Pragmatic.Imaging.Codecs.Transforms;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     Paints a <see cref="Paint" /> through a row of coverage with a blend mode: the paint's alpha, times the coverage,
///     times the opacity, is how much of the blend shows. The arithmetic is <see cref="ImageComposition" />'s, the W3C
///     Compositing and Blending specification's on straight colour scaled to 0..1, so every format takes it: a grey image the
///     result's BT.601 luma, one without alpha stays opaque. Through a <see cref="ClipMask" />, the coverage is multiplied
///     by the mask's.
/// </summary>
internal readonly struct PaintSink(PixelBuffer image, Paint paint, BlendMode mode, float opacity, ClipMask? clip, float[] below, float[] above)
    : ICoverageSink
{
    public void Row(int y, int left, ReadOnlySpan<float> coverage)
    {
        var mask = clip is null ? default : clip.Row(y).Slice(left, coverage.Length);
        var format = image.Format;
        var bytes = image.BytesPerPixel;
        var pixels = image.Row(y).Slice(left * bytes, coverage.Length * bytes);
        var floats = below.AsSpan(0, coverage.Length * 4);
        var colours = above.AsSpan(0, coverage.Length * 4);
        PixelRows.Widen(format, pixels, floats);
        paint.Shade(y, left, colours);

        var scale = PixelRows.Scale(format);
        var unit = 1f / scale;
        var gray = format.IsGray();
        for (var x = 0; x < coverage.Length; x++)
        {
            var i = x * 4;
            var sa = coverage[x] * colours[i + 3] * opacity;
            if (clip is not null)
                sa *= mask[x] / 255f;
            if (!(sa > 0f))
                continue;

            var ba = floats[i + 3] * unit;
            var outAlpha = sa + ba - sa * ba;
            var toScale = scale / outAlpha;
            for (var c = 0; c < 3; c++)
            {
                var cs = colours[i + c];
                var cb = floats[i + c] * unit;
                var mixed = mode == BlendMode.Normal ? cs : (1f - ba) * cs + ba * ImageComposition.Blend(mode, cb, cs);
                floats[i + c] = (sa * mixed + (1f - sa) * ba * cb) * toScale;
            }

            floats[i + 3] = outAlpha * scale;
            if (gray)
                floats[i] = 0.299f * floats[i] + 0.587f * floats[i + 1] + 0.114f * floats[i + 2];
        }

        PixelRows.Narrow(format, floats, pixels);
    }
}
