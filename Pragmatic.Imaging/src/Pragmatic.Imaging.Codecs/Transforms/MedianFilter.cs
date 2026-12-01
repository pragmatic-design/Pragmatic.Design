using System.Buffers;

namespace Pragmatic.Imaging.Codecs.Transforms;

/// <summary>
///     The median of a square window, edges repeated. An 8-bit format keeps a histogram of the window per channel and slides
///     it along the row, so each step adds one column and drops one, and the median moves from where it was (Huang's
///     algorithm): the cost per pixel grows with the radius, not with its square. Other formats sort the window.
/// </summary>
internal static class MedianFilter
{
    public static PixelBuffer Apply(PixelBuffer source, int radius) =>
        source.Format.BitsPerChannel() == 8 ? Histogram(source, radius) : Sorted(source, radius);

    private static PixelBuffer Histogram(PixelBuffer source, int radius)
    {
        var (width, height) = (source.Width, source.Height);
        var channels = source.Format.BytesPerPixel();
        var side = 2 * radius + 1;
        var rank = side * side / 2;
        var counts = ArrayPool<int>.Shared.Rent(256 * channels);
        Span<int> median = stackalloc int[channels];
        Span<int> below = stackalloc int[channels];
        var pixels = source.Pixels;
        var result = new PixelBuffer(width, height, source.Format);
        try
        {
            var output = result.Pixels;
            for (var y = 0; y < height; y++)
            {
                var histogram = counts.AsSpan(0, 256 * channels);
                histogram.Clear();
                // With the median at zero nothing is under it; the first pixel's search moves it up from there.
                median.Clear();
                below.Clear();
                for (var dy = -radius; dy <= radius; dy++)
                {
                    var row = Math.Clamp(y + dy, 0, height - 1) * width;
                    for (var dx = -radius; dx <= radius; dx++)
                        Add(pixels, (row + Math.Clamp(dx, 0, width - 1)) * channels, channels, histogram, median, below, 1);
                }

                for (var x = 0; x < width; x++)
                {
                    if (x > 0)
                    {
                        var leaving = Math.Clamp(x - radius - 1, 0, width - 1);
                        var entering = Math.Min(x + radius, width - 1);
                        for (var dy = -radius; dy <= radius; dy++)
                        {
                            var row = Math.Clamp(y + dy, 0, height - 1) * width;
                            Add(pixels, (row + leaving) * channels, channels, histogram, median, below, -1);
                            Add(pixels, (row + entering) * channels, channels, histogram, median, below, 1);
                        }
                    }

                    var at = (y * width + x) * channels;
                    for (var c = 0; c < channels; c++)
                    {
                        var counted = histogram.Slice(c * 256, 256);
                        // below counts the window's values under median; move median until rank falls inside its bin.
                        while (below[c] > rank)
                            below[c] -= counted[--median[c]];
                        while (below[c] + counted[median[c]] <= rank)
                            below[c] += counted[median[c]++];
                        output[at + c] = (byte)median[c];
                    }
                }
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
            ArrayPool<int>.Shared.Return(counts);
        }
    }

    // Counts one pixel in or out of the window, keeping each channel's count of values under its current median.
    private static void Add(ReadOnlySpan<byte> pixels, int at, int channels, Span<int> histogram, ReadOnlySpan<int> median, Span<int> below, int delta)
    {
        for (var c = 0; c < channels; c++)
        {
            var value = pixels[at + c];
            histogram[c * 256 + value] += delta;
            if (value < median[c])
                below[c] += delta;
        }
    }

    private static PixelBuffer Sorted(PixelBuffer source, int radius)
    {
        var format = source.Format;
        var (width, height) = (source.Width, source.Height);
        var side = 2 * radius + 1;
        var pool = ArrayPool<float>.Shared;
        var floats = pool.Rent(width * height * 4);
        var window = pool.Rent(side * side);
        var line = pool.Rent(width * 4);
        var result = new PixelBuffer(width, height, format);
        try
        {
            var all = floats.AsSpan(0, width * height * 4);
            for (var y = 0; y < height; y++)
                PixelRows.Widen(format, source.Row(y), all.Slice(y * width * 4, width * 4));

            var values = window.AsSpan(0, side * side);
            var row = line.AsSpan(0, width * 4);
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    for (var c = 0; c < 4; c++)
                    {
                        var n = 0;
                        for (var dy = -radius; dy <= radius; dy++)
                        {
                            var sy = Math.Clamp(y + dy, 0, height - 1);
                            for (var dx = -radius; dx <= radius; dx++)
                                values[n++] = all[(sy * width + Math.Clamp(x + dx, 0, width - 1)) * 4 + c];
                        }

                        values.Sort();
                        row[x * 4 + c] = values[values.Length / 2];
                    }
                }

                PixelRows.Narrow(format, row, result.Row(y));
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
            pool.Return(floats);
            pool.Return(window);
            pool.Return(line);
        }
    }
}
