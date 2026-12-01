using System.Buffers;

namespace Pragmatic.Imaging.Codecs.Transforms;

/// <summary>
///     Neighbourhood filters: a convolution with any kernel, the median, and Sobel's edges. Each reads past the image's edge
///     as the edge pixel repeated, as SciPy's <c>mode="nearest"</c> does, and returns a new image in the source's format.
///     The unsharp mask is <see cref="GaussianBlur.Unsharpen" />.
/// </summary>
public static class ImageFilters
{
    /// <summary>
    ///     Each colour channel replaced by the sum of its neighbours weighted by <paramref name="kernel" />, plus
    ///     <paramref name="bias" /> times the format's top (so 0.5 is mid-grey in any format); alpha is kept. The kernel is
    ///     <paramref name="kernelWidth" /> wide, row by row, both its sides odd, and its weight at (i, j) multiplies the pixel it
    ///     lies over when centred on the target, without flipping: SciPy's <c>correlate</c>, which is what an editor's
    ///     "custom filter" applies.
    /// </summary>
    /// <remarks>
    ///     The colour is straight, not premultiplied: a kernel whose weights sum to zero, an edge detector, has no meaning on
    ///     premultiplied colour divided back by a summed alpha. Alpha is kept for the same reason, or such a kernel would make
    ///     the image transparent.
    /// </remarks>
    public static PixelBuffer Convolve(PixelBuffer source, ReadOnlySpan<float> kernel, int kernelWidth, float bias = 0f)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (kernelWidth < 1 || kernelWidth % 2 == 0 || kernel.Length % kernelWidth != 0 || kernel.Length / kernelWidth % 2 == 0)
            throw new ArgumentException("The kernel must be a rectangle whose width and height are both odd.", nameof(kernel));
        foreach (var weight in kernel)
        {
            if (!float.IsFinite(weight))
                throw new ArgumentException("Every weight of the kernel must be a finite number.", nameof(kernel));
        }

        if (!float.IsFinite(bias))
            throw new ArgumentOutOfRangeException(nameof(bias), bias, "The bias must be a finite number.");

        var format = source.Format;
        var scale = PixelRows.Scale(format);
        var (width, height) = (source.Width, source.Height);
        var halfWidth = kernelWidth / 2;
        var kernelHeight = kernel.Length / kernelWidth;
        var halfHeight = kernelHeight / 2;
        var paddedFloats = (width + 2 * halfWidth) * 4;
        var pool = ArrayPool<float>.Shared;
        var padded = pool.Rent(paddedFloats * height);
        var sum = pool.Rent(width * 4);
        var result = new PixelBuffer(width, height, format);
        try
        {
            var rows = padded.AsSpan(0, paddedFloats * height);
            for (var y = 0; y < height; y++)
                WidenPadded(format, source.Row(y), rows.Slice(y * paddedFloats, paddedFloats), width, halfWidth);

            var acc = sum.AsSpan(0, width * 4);
            for (var y = 0; y < height; y++)
            {
                acc.Clear();
                for (var j = 0; j < kernelHeight; j++)
                {
                    var row = rows.Slice(Math.Clamp(y + j - halfHeight, 0, height - 1) * paddedFloats, paddedFloats);
                    for (var i = 0; i < kernelWidth; i++)
                    {
                        var weight = kernel[j * kernelWidth + i];
                        if (weight != 0f)
                            PixelRows.MultiplyAdd(row.Slice(i * 4, width * 4), weight, acc);
                    }
                }

                var own = rows.Slice(y * paddedFloats + halfWidth * 4, width * 4);
                var offset = bias * scale;
                for (var p = 0; p < acc.Length; p += 4)
                {
                    acc[p] += offset;
                    acc[p + 1] += offset;
                    acc[p + 2] += offset;
                    acc[p + 3] = own[p + 3];
                }

                PixelRows.Narrow(format, acc, result.Row(y));
            }

            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
        finally
        {
            pool.Return(padded);
            pool.Return(sum);
        }
    }

    /// <summary>
    ///     Each channel, alpha included, replaced by the median of the (2 × <paramref name="radius" /> + 1)² square around it:
    ///     what removes salt-and-pepper noise and keeps edges. Channels are filtered independently, as SciPy's
    ///     <c>median_filter</c> filters each.
    /// </summary>
    public static PixelBuffer Median(PixelBuffer source, int radius)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfLessThan(radius, 1);
        return MedianFilter.Apply(source, radius);
    }

    /// <summary>
    ///     The gradient magnitude of the luma (ITU-R BT.601, as <see cref="PixelAdjustments.Grayscale" /> weighs it), in
    ///     scikit-image's scale: each of Sobel's two kernels divided by four, the magnitude √((h² + v²) / 2), so a step from
    ///     black to white reads about 0.7 of the top. Written grey to red, green and blue; alpha is kept.
    /// </summary>
    public static PixelBuffer Sobel(PixelBuffer source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var format = source.Format;
        var (width, height) = (source.Width, source.Height);
        var pool = ArrayPool<float>.Shared;
        var luma = pool.Rent(width * height);
        var line = pool.Rent(width * 4);
        var result = new PixelBuffer(width, height, format);
        try
        {
            var plane = luma.AsSpan(0, width * height);
            var pixels = line.AsSpan(0, width * 4);
            for (var y = 0; y < height; y++)
            {
                PixelRows.Widen(format, source.Row(y), pixels);
                var target = plane.Slice(y * width, width);
                for (var x = 0; x < width; x++)
                    target[x] = 0.299f * pixels[x * 4] + 0.587f * pixels[x * 4 + 1] + 0.114f * pixels[x * 4 + 2];
            }

            for (var y = 0; y < height; y++)
            {
                PixelRows.Widen(format, source.Row(y), pixels);
                var above = plane.Slice(Math.Max(y - 1, 0) * width, width);
                var middle = plane.Slice(y * width, width);
                var below = plane.Slice(Math.Min(y + 1, height - 1) * width, width);
                for (var x = 0; x < width; x++)
                {
                    var left = Math.Max(x - 1, 0);
                    var right = Math.Min(x + 1, width - 1);
                    var horizontal = (above[left] + 2f * above[x] + above[right] - below[left] - 2f * below[x] - below[right]) * 0.25f;
                    var vertical = (above[left] + 2f * middle[left] + below[left] - above[right] - 2f * middle[right] - below[right]) * 0.25f;
                    var magnitude = MathF.Sqrt((horizontal * horizontal + vertical * vertical) * 0.5f);
                    pixels[x * 4] = pixels[x * 4 + 1] = pixels[x * 4 + 2] = magnitude;
                }

                PixelRows.Narrow(format, pixels, result.Row(y));
            }

            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
        finally
        {
            pool.Return(luma);
            pool.Return(line);
        }
    }

    // A source row as floats with halfWidth copies of its edge pixels on either side.
    private static void WidenPadded(PixelFormat format, ReadOnlySpan<byte> row, Span<float> padded, int width, int halfWidth)
    {
        var pixels = padded.Slice(halfWidth * 4, width * 4);
        PixelRows.Widen(format, row, pixels);
        var first = pixels[..4];
        var last = pixels.Slice((width - 1) * 4, 4);
        for (var p = 0; p < halfWidth; p++)
        {
            first.CopyTo(padded[(p * 4)..]);
            last.CopyTo(padded[((halfWidth + width + p) * 4)..]);
        }
    }
}
