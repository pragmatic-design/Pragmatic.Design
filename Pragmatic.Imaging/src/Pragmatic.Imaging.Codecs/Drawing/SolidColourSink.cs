using Pragmatic.Imaging.Codecs.Transforms;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     Paints one straight colour through a row of coverage in source-over: the colour's alpha times the coverage is how
///     much of it shows. The arithmetic is <see cref="ImageComposition" />'s normal mode, on straight colour scaled to 0..1,
///     so every format takes it: a grey image the result's BT.601 luma, one without alpha stays opaque.
/// </summary>
internal readonly struct SolidColourSink(PixelBuffer image, Rgba colour, float[] row) : ICoverageSink
{
    public void Row(int y, int left, ReadOnlySpan<float> coverage)
    {
        var format = image.Format;
        var bytes = image.BytesPerPixel;
        var pixels = image.Row(y).Slice(left * bytes, coverage.Length * bytes);
        var floats = row.AsSpan(0, coverage.Length * 4);
        PixelRows.Widen(format, pixels, floats);

        var scale = PixelRows.Scale(format);
        var unit = 1f / scale;
        var alpha = colour.A / 255f;
        var red = colour.R / 255f;
        var green = colour.G / 255f;
        var blue = colour.B / 255f;
        var gray = format.IsGray();
        for (var x = 0; x < coverage.Length; x++)
        {
            var sa = coverage[x] * alpha;
            if (!(sa > 0f))
                continue;

            var i = x * 4;
            var ba = floats[i + 3] * unit;
            var outAlpha = sa + ba - sa * ba;
            var below = (1f - sa) * ba;
            var toScale = scale / outAlpha;
            floats[i] = (sa * red + below * floats[i] * unit) * toScale;
            floats[i + 1] = (sa * green + below * floats[i + 1] * unit) * toScale;
            floats[i + 2] = (sa * blue + below * floats[i + 2] * unit) * toScale;
            floats[i + 3] = outAlpha * scale;
            if (gray)
                floats[i] = 0.299f * floats[i] + 0.587f * floats[i + 1] + 0.114f * floats[i + 2];
        }

        PixelRows.Narrow(format, floats, pixels);
    }
}
