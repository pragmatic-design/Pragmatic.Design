namespace Pragmatic.Imaging.Codecs.Analysis;

/// <summary>
///     How many pixels hold each 8-bit value, channel by channel, and of the luma. The luma is ITU-R 601-2's as Pillow's
///     <c>L</c> computes it in integers, <c>(19595 R + 38470 G + 7471 B + 32768) >> 16</c>, alpha ignored. Deeper formats are
///     read at 8 bits; a format without alpha counts every pixel at 255, grey ones count their value in all three colours.
/// </summary>
public sealed class ImageHistogram
{
    private readonly int[] _red = new int[256];
    private readonly int[] _green = new int[256];
    private readonly int[] _blue = new int[256];
    private readonly int[] _alpha = new int[256];
    private readonly int[] _luma = new int[256];

    private ImageHistogram()
    {
    }

    public IReadOnlyList<int> Red => _red;

    public IReadOnlyList<int> Green => _green;

    public IReadOnlyList<int> Blue => _blue;

    public IReadOnlyList<int> Alpha => _alpha;

    public IReadOnlyList<int> Luma => _luma;

    /// <summary>The histograms of <paramref name="image" />.</summary>
    public static ImageHistogram Of(PixelBuffer image)
    {
        ArgumentNullException.ThrowIfNull(image);
        using var lease = new Rgba8Lease(image);
        var histogram = new ImageHistogram();
        var rgba = lease.Image.Pixels;
        for (var p = 0; p < rgba.Length; p += 4)
        {
            int r = rgba[p], g = rgba[p + 1], b = rgba[p + 2];
            histogram._red[r]++;
            histogram._green[g]++;
            histogram._blue[b]++;
            histogram._alpha[rgba[p + 3]]++;
            histogram._luma[Luma601(r, g, b)]++;
        }

        return histogram;
    }

    internal static int Luma601(int r, int g, int b) => (r * 19595 + g * 38470 + b * 7471 + 0x8000) >> 16;
}
