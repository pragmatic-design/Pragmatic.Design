using System.Numerics;
using Pragmatic.Imaging.Codecs.Transforms;

namespace Pragmatic.Imaging.Codecs.Analysis;

/// <summary>
///     64-bit fingerprints that stay close when an image is resized, recompressed or slightly retouched, and differ when it
///     shows something else: compare two with <see cref="Distance" />, the bits that differ. As the ImageHash package computes
///     them: the image in grey (Pillow's <c>L</c>), resized with Lanczos over the whole reduction, then
///     <list type="bullet">
///         <item><see cref="Difference" /> (dHash): 9 × 8 pixels, a bit where a pixel is brighter than the one to its left;</item>
///         <item><see cref="Dct" /> (pHash): 32 × 32 pixels, their two-dimensional DCT-II, a bit where one of the 8 × 8 lowest
///         frequencies is above their median.</item>
///     </list>
///     The bits run row by row, the first the most significant, so <c>hash.ToString("x16")</c> is ImageHash's string.
/// </summary>
public static class PerceptualHash
{
    private const int Bits = 8;
    private const int DctSide = Bits * 4;

    /// <summary>The difference hash (dHash) of <paramref name="image" />.</summary>
    public static ulong Difference(PixelBuffer image)
    {
        ArgumentNullException.ThrowIfNull(image);
        using var grey = Grey(image, Bits + 1, Bits);
        var hash = 0UL;
        for (var y = 0; y < Bits; y++)
        {
            var row = grey.Row(y);
            for (var x = 0; x < Bits; x++)
            {
                if (row[x + 1] > row[x])
                    hash |= 1UL << (63 - (y * Bits + x));
            }
        }

        return hash;
    }

    /// <summary>The perceptual hash (pHash) of <paramref name="image" />.</summary>
    public static ulong Dct(PixelBuffer image)
    {
        ArgumentNullException.ThrowIfNull(image);
        using var grey = Grey(image, DctSide, DctSide);

        // Only the 8 lowest frequencies on each axis are needed: down the columns first, then along those 8 rows.
        Span<double> columns = stackalloc double[Bits * DctSide];
        for (var k = 0; k < Bits; k++)
        {
            for (var x = 0; x < DctSide; x++)
            {
                var sum = 0.0;
                for (var y = 0; y < DctSide; y++)
                    sum += grey.Row(y)[x] * Cosine(k, y);
                columns[k * DctSide + x] = sum;
            }
        }

        Span<double> low = stackalloc double[Bits * Bits];
        for (var k = 0; k < Bits; k++)
        {
            for (var l = 0; l < Bits; l++)
            {
                var sum = 0.0;
                for (var x = 0; x < DctSide; x++)
                    sum += columns[k * DctSide + x] * Cosine(l, x);
                low[k * Bits + l] = sum;
            }
        }

        Span<double> sorted = stackalloc double[Bits * Bits];
        low.CopyTo(sorted);
        sorted.Sort();
        var median = (sorted[Bits * Bits / 2 - 1] + sorted[Bits * Bits / 2]) / 2;

        var hash = 0UL;
        for (var i = 0; i < Bits * Bits; i++)
        {
            if (low[i] > median)
                hash |= 1UL << (63 - i);
        }

        return hash;
    }

    /// <summary>How many bits differ between two hashes: 0 for the same picture, around 32 for unrelated ones.</summary>
    public static int Distance(ulong first, ulong second) => BitOperations.PopCount(first ^ second);

    // DCT-II's basis without its constant factor, which the median comparison does not see.
    private static double Cosine(int frequency, int sample) => Math.Cos(Math.PI * frequency * (2 * sample + 1) / (2.0 * DctSide));

    private static PixelBuffer Grey(PixelBuffer image, int width, int height)
    {
        using var lease = new Rgba8Lease(image);
        var source = lease.Image;
        using var grey = new PixelBuffer(source.Width, source.Height, PixelFormat.Gray8);
        var rgba = source.Pixels;
        var luma = grey.Pixels;
        for (int i = 0, p = 0; i < luma.Length; i++, p += 4)
            luma[i] = (byte)ImageHistogram.Luma601(rgba[p], rgba[p + 1], rgba[p + 2]);
        return Resampler.Resize(grey, width, height, ResizeFilter.Lanczos3, exact: true);
    }
}
