using System.Runtime.InteropServices;

namespace Pragmatic.Imaging.Codecs.Transforms;

/// <summary>
///     Resizes RGBA pixels in two separable passes, vertical first: each destination row is a weighted
///     sum of whole source rows (a vector at a time, the pass that vectorises best), then that one row
///     is resampled horizontally into the destination width. Source rows are converted to floats once,
///     into a window that slides down the image. The weights are computed once per axis. An image with any
///     translucent pixel is resampled premultiplied, colour times alpha, so a transparent neighbour does not
///     darken an edge; an opaque one, where premultiplying changes nothing, takes the straight path, the
///     native library's arithmetic. Any pixel format: rows are widened to floats in the format's scale.
/// </summary>
public static class Resampler
{
    /// <summary>
    ///     Resizes <paramref name="source" /> to <paramref name="width" /> × <paramref name="height" />.
    ///     A large reduction is first halved (<see cref="BoxReduce" />) while the image is still at least twice the
    ///     target on both sides; the kernel then covers a factor below two. <paramref name="exact" /> runs
    ///     the kernel over the whole reduction instead: closer to the ideal filter, several times slower.
    ///     <see cref="StreamingResize" /> makes the same decisions from the sizes alone, for rows that arrive one at a time.
    /// </summary>
    public static PixelBuffer Resize(PixelBuffer source, int width, int height, ResizeFilter filter = ResizeFilter.Lanczos3, bool exact = false)
    {
        ArgumentNullException.ThrowIfNull(source);
        return Resize(source, (AxisGeometry.Of(source.Width), AxisGeometry.Of(source.Height)), width, height, filter, exact);
    }

    /// <summary>
    ///     <see cref="Resize(PixelBuffer, int, int, ResizeFilter, bool)" /> of an image that is itself a reduction of the source
    ///     <paramref name="geometry" /> places it on: a JPEG decoded at a DCT reduction (#1086).
    /// </summary>
    internal static PixelBuffer Resize(PixelBuffer source, (AxisGeometry Horizontal, AxisGeometry Vertical) geometry, int width, int height,
        ResizeFilter filter = ResizeFilter.Lanczos3, bool exact = false)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);

        if (filter == ResizeFilter.Nearest)
            return Nearest(source, width, height);

        // Halving keeps an opaque image opaque, so one scan of the source decides for every step.
        var translucent = !PixelRows.IsOpaque(source);
        if (!exact && source.Width >= width * 2 && source.Height >= height * 2)
        {
            geometry = (geometry.Horizontal.Halved(source.Width), geometry.Vertical.Halved(source.Height));
            var reduced = BoxReduce.Half(source, translucent);
            try
            {
                while (reduced.Width >= width * 2 && reduced.Height >= height * 2)
                {
                    geometry = (geometry.Horizontal.Halved(reduced.Width), geometry.Vertical.Halved(reduced.Height));
                    var next = BoxReduce.Half(reduced, translucent);
                    reduced.Dispose();
                    reduced = next;
                }

                return reduced.Width == width && reduced.Height == height
                    ? reduced
                    : ResizeWithKernel(reduced, geometry, width, height, filter, translucent);
            }
            finally
            {
                if (reduced.Width != width || reduced.Height != height)
                    reduced.Dispose();
            }
        }

        return ResizeWithKernel(source, geometry, width, height, filter, translucent);
    }

    private static PixelBuffer ResizeWithKernel(PixelBuffer source, (AxisGeometry Horizontal, AxisGeometry Vertical) geometry, int width, int height,
        ResizeFilter filter, bool translucent)
    {
        var destination = new PixelBuffer(width, height, source.Format);
        // A plain local, not a using one: a using variable is read-only, and the sink's calls would run on copies.
        var sink = new KernelRowSink(source.Width, source.Height, geometry, source.Format, translucent, filter, destination);
        try
        {
            for (var row = 0; row < source.Height; row++)
                sink.Accept(source.Row(row));
            return destination;
        }
        catch
        {
            destination.Dispose();
            throw;
        }
        finally
        {
            sink.Dispose();
        }
    }

    private static PixelBuffer Nearest(PixelBuffer source, int width, int height)
    {
        var destination = new PixelBuffer(width, height, source.Format);
        var xScale = (double)source.Width / width;
        var yScale = (double)source.Height / height;
        var columns = new int[width];
        for (var x = 0; x < width; x++)
            columns[x] = Math.Min(source.Width - 1, (int)((x + 0.5) * xScale));

        var bytes = source.BytesPerPixel;
        for (var y = 0; y < height; y++)
        {
            var sourceRow = source.Row(Math.Min(source.Height - 1, (int)((y + 0.5) * yScale)));
            var row = destination.Row(y);
            if (bytes == 4)
            {
                var sourcePixels = MemoryMarshal.Cast<byte, uint>(sourceRow);
                var pixels = MemoryMarshal.Cast<byte, uint>(row);
                for (var x = 0; x < width; x++)
                    pixels[x] = sourcePixels[columns[x]];
                continue;
            }

            for (var x = 0; x < width; x++)
                sourceRow.Slice(columns[x] * bytes, bytes).CopyTo(row[(x * bytes)..]);
        }

        return destination;
    }
}
