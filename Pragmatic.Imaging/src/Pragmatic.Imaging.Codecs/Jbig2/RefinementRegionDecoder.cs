using Pragmatic.Imaging.Codecs.Arithmetic;

namespace Pragmatic.Imaging.Codecs.Jbig2;

/// <summary>
///     The generic refinement region decoding procedure (T.88 6.3): a bitmap coded against a reference bitmap, in one of
///     two templates, with typical prediction.
/// </summary>
internal static class RefinementRegionDecoder
{
    private const int Adaptive = int.MinValue;

    // Each template: the pixels of the region being decoded, then of the reference, context bit 0 first (6.3.5.3, in
    // the order jbig2dec builds the context); (Adaptive, n) is the n-th adaptive pixel, the first on the region, the
    // second on the reference.
    private static readonly (int X, int Y)[][] OfTheRegion =
    [
        [(-1, 0), (1, -1), (0, -1), (Adaptive, 0)],
        [(-1, 0), (1, -1), (0, -1), (-1, -1)],
    ];

    private static readonly (int X, int Y)[][] OfTheReference =
    [
        [(1, 1), (0, 1), (-1, 1), (1, 0), (0, 0), (-1, 0), (1, -1), (0, -1), (Adaptive, 1)],
        [(1, 1), (0, 1), (1, 0), (0, 0), (-1, 0), (0, -1)],
    ];

    // The SLTP context of typical prediction (6.3.5.6, Figures 14 and 15): the reference's centre pixel alone, in both
    // templates, as PDFBox and PDFium read it. jbig2dec uses for template 1 the pixel right of the centre (its 0x40).
    private static ReadOnlySpan<ushort> TypicalContexts => [0x100, 0x080];

    /// <summary>
    ///     Decodes a <paramref name="width" /> x <paramref name="height" /> region against <paramref name="reference" />,
    ///     whose pixel (x - dx, y - dy) is the one in line with the region's (x, y). <paramref name="adaptive" /> holds
    ///     template 0's two adaptive pixels, x then y, as the segment gives them, and is empty for template 1.
    /// </summary>
    public static Jbig2Bitmap Decode(ReadOnlyMemory<byte> data, int width, int height, int template, bool typicalPrediction,
        ReadOnlySpan<sbyte> adaptive, Jbig2Bitmap reference, int dx, int dy, Jbig2Budget budget) =>
        Decode(new MqDecoder(data), new byte[ContextCount(template)], width, height, template, typicalPrediction, adaptive, reference, dx, dy,
            budget);

    /// <summary>The contexts a template's coding has: one for each value of its pixels on the region and the reference.</summary>
    public static int ContextCount(int template) => 1 << (OfTheRegion[template].Length + OfTheReference[template].Length);

    /// <summary>
    ///     Decodes a region from <paramref name="coder" /> in <paramref name="contexts" />, which the refined symbols of a
    ///     text region or a symbol dictionary share (6.4.11, 6.5.8.2).
    /// </summary>
    public static Jbig2Bitmap Decode(MqDecoder coder, byte[] contexts, int width, int height, int template, bool typicalPrediction,
        ReadOnlySpan<sbyte> adaptive, Jbig2Bitmap reference, int dx, int dy, Jbig2Budget budget)
    {
        var (regionX, regionY) = Resolve(OfTheRegion[template], adaptive);
        var (referenceX, referenceY) = Resolve(OfTheReference[template], adaptive);
        var shift = regionX.Length;
        var bitmap = new Jbig2Bitmap(width, height);
        var typical = false;
        for (var y = 0; y < height; y++)
        {
            if (typicalPrediction)
                typical ^= coder.Decode(ref contexts[TypicalContexts[template]]) != 0;
            var ry = y - dy;
            for (var x = 0; x < width; x++)
            {
                var rx = x - dx;
                if (typical && Uniform(reference, rx, ry) is { } implied)
                {
                    // TPGRPIX: where the reference is one colour all round, the pixel is that colour and is not coded.
                    if (implied != 0)
                        bitmap.SetBlack(x, y);
                    continue;
                }

                var context = 0;
                for (var i = 0; i < regionX.Length; i++)
                    context |= bitmap.Get(x + regionX[i], y + regionY[i]) << i;
                for (var i = 0; i < referenceX.Length; i++)
                    context |= reference.Get(rx + referenceX[i], ry + referenceY[i]) << (shift + i);
                if (coder.Decode(ref contexts[context]) != 0)
                    bitmap.SetBlack(x, y);
            }

            budget.Row();
        }

        return bitmap;
    }

    private static (int[] X, int[] Y) Resolve((int X, int Y)[] pixels, ReadOnlySpan<sbyte> adaptive)
    {
        var xs = new int[pixels.Length];
        var ys = new int[pixels.Length];
        for (var i = 0; i < pixels.Length; i++)
        {
            var (x, y) = pixels[i];
            (xs[i], ys[i]) = x == Adaptive ? (adaptive[2 * y], adaptive[2 * y + 1]) : (x, y);
        }

        return (xs, ys);
    }

    // The colour of the 3 x 3 pixels of the reference around (x, y), or null if they are not all one colour.
    private static int? Uniform(Jbig2Bitmap reference, int x, int y)
    {
        var first = reference.Get(x - 1, y - 1);
        for (var j = -1; j <= 1; j++)
        {
            for (var i = -1; i <= 1; i++)
            {
                if (reference.Get(x + i, y + j) != first)
                    return null;
            }
        }

        return first;
    }
}
