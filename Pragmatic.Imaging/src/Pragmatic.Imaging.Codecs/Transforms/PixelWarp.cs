namespace Pragmatic.Imaging.Codecs.Transforms;

/// <summary>
///     Resamples an image through a projective map: each output pixel is the source sampled, bilinearly, where the inverse
///     map sends it. Coordinates are pixel centres at integer positions, as scikit-image's <c>warp</c> takes them; a
///     neighbour outside the source reads as the background, so an edge fades into it over half a pixel.
/// </summary>
/// <remarks>
///     The weighted sum is formed on premultiplied colour, so a transparent background does not darken the edge it meets,
///     and the result is divided back. On an opaque image premultiplying changes nothing. The source is widened to floats
///     once, in any format, and the output narrowed back to the source's format.
/// </remarks>
internal static class PixelWarp
{
    /// <summary>
    ///     The <paramref name="width" /> × <paramref name="height" /> image whose pixel (x, y) is the source at
    ///     <c>inverse · (x, y, 1)</c>, a 3 × 3 matrix in row-major order, the third row dividing for a perspective.
    /// </summary>
    public static PixelBuffer Warp(PixelBuffer source, ReadOnlySpan<double> inverse, int width, int height, Rgba background)
    {
        var scale = PixelRows.Scale(source.Format);
        var sourceWidth = source.Width;
        var sourceHeight = source.Height;
        var floats = System.Buffers.ArrayPool<float>.Shared.Rent(sourceWidth * sourceHeight * 4);
        var rowBuffer = System.Buffers.ArrayPool<float>.Shared.Rent(width * 4);
        var output = new PixelBuffer(width, height, source.Format);
        try
        {
            var all = floats.AsSpan(0, sourceWidth * sourceHeight * 4);
            for (var y = 0; y < sourceHeight; y++)
            {
                var row = all.Slice(y * sourceWidth * 4, sourceWidth * 4);
                PixelRows.Widen(source.Format, source.Row(y), row);
                PixelRows.Premultiply(row, scale);
            }

            var a = background.A / 255f * scale;
            Span<float> fill = [background.R / 255f * a, background.G / 255f * a, background.B / 255f * a, a];
            var outRow = rowBuffer.AsSpan(0, width * 4);
            Span<float> pixel = stackalloc float[4];
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var w = inverse[6] * x + inverse[7] * y + inverse[8];
                    var sx = (inverse[0] * x + inverse[1] * y + inverse[2]) / w;
                    var sy = (inverse[3] * x + inverse[4] * y + inverse[5]) / w;
                    Sample(all, sourceWidth, sourceHeight, sx, sy, fill, pixel);
                    pixel.CopyTo(outRow.Slice(x * 4, 4));
                }

                PixelRows.Unpremultiply(outRow, scale);
                PixelRows.Narrow(source.Format, outRow, output.Row(y));
            }

            return output;
        }
        catch
        {
            output.Dispose();
            throw;
        }
        finally
        {
            System.Buffers.ArrayPool<float>.Shared.Return(floats);
            System.Buffers.ArrayPool<float>.Shared.Return(rowBuffer);
        }
    }

    // Bilinear: the four neighbours around (sx, sy), each the background when it lies outside the source.
    private static void Sample(ReadOnlySpan<float> all, int width, int height, double sx, double sy, ReadOnlySpan<float> fill, Span<float> pixel)
    {
        if (!double.IsFinite(sx) || !double.IsFinite(sy))
        {
            fill.CopyTo(pixel);
            return;
        }

        var x0 = (int)Math.Floor(sx);
        var y0 = (int)Math.Floor(sy);
        var fx = (float)(sx - x0);
        var fy = (float)(sy - y0);
        var topLeft = At(all, width, height, x0, y0, fill);
        var topRight = At(all, width, height, x0 + 1, y0, fill);
        var bottomLeft = At(all, width, height, x0, y0 + 1, fill);
        var bottomRight = At(all, width, height, x0 + 1, y0 + 1, fill);
        for (var c = 0; c < 4; c++)
        {
            var top = (1 - fx) * topLeft[c] + fx * topRight[c];
            var bottom = (1 - fx) * bottomLeft[c] + fx * bottomRight[c];
            pixel[c] = (1 - fy) * top + fy * bottom;
        }
    }

    private static ReadOnlySpan<float> At(ReadOnlySpan<float> all, int width, int height, int x, int y, ReadOnlySpan<float> fill) =>
        (uint)x < (uint)width && (uint)y < (uint)height ? all.Slice((y * width + x) * 4, 4) : fill;
}
