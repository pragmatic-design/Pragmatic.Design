using Pragmatic.Imaging.Codecs.Arithmetic;
using Pragmatic.Imaging.Codecs.Ccitt;

namespace Pragmatic.Imaging.Codecs.Jbig2;

/// <summary>
///     The generic region decoding procedure (T.88 6.2): a bitmap coded pixel by pixel with the MQ coder in one of four
///     templates, with typical prediction, or coded with MMR (T.6).
/// </summary>
internal static class GenericRegionDecoder
{
    // The pixels of each template, context bit 0 first (6.2.5.3, in the order jbig2dec builds the context); an entry of
    // (Adaptive, n) is the n-th adaptive pixel. The order matters only for typical prediction, whose SLTP context is a
    // fixed number in it (6.2.5.7).
    private const int Adaptive = int.MinValue;

    private static readonly (int X, int Y)[][] Templates =
    [
        [(-1, 0), (-2, 0), (-3, 0), (-4, 0), (Adaptive, 0), (2, -1), (1, -1), (0, -1), (-1, -1), (-2, -1), (Adaptive, 1), (Adaptive, 2), (1, -2), (0, -2), (-1, -2), (Adaptive, 3)],
        [(-1, 0), (-2, 0), (-3, 0), (Adaptive, 0), (2, -1), (1, -1), (0, -1), (-1, -1), (-2, -1), (2, -2), (1, -2), (0, -2), (-1, -2)],
        [(-1, 0), (-2, 0), (Adaptive, 0), (1, -1), (0, -1), (-1, -1), (-2, -1), (1, -2), (0, -2), (-1, -2)],
        [(-1, 0), (-2, 0), (-3, 0), (-4, 0), (Adaptive, 0), (1, -1), (0, -1), (-1, -1), (-2, -1), (-3, -1)],
    ];

    private static ReadOnlySpan<ushort> TypicalContexts => [0x9B25, 0x0795, 0x00E5, 0x0195];

    /// <summary>The number of adaptive pixels a template has: four for template 0, one for the others.</summary>
    public static int AdaptivePixels(int template) => template == 0 ? 4 : 1;

    /// <summary>
    ///     Decodes a <paramref name="width" /> x <paramref name="height" /> region coded with the MQ coder;
    ///     <paramref name="adaptive" /> holds the adaptive pixels, x then y, as the segment gives them.
    /// </summary>
    public static Jbig2Bitmap Arithmetic(ReadOnlyMemory<byte> data, int width, int height, int template, bool typicalPrediction,
        ReadOnlySpan<sbyte> adaptive, Jbig2Budget budget) =>
        Arithmetic(new MqDecoder(data), new byte[ContextCount(template)], width, height, template, typicalPrediction, adaptive, budget);

    /// <summary>The contexts a template's coding has: one for each value of its pixels.</summary>
    public static int ContextCount(int template) => 1 << Templates[template].Length;

    /// <summary>
    ///     Decodes a region from <paramref name="coder" /> in <paramref name="contexts" />, which a symbol dictionary keeps
    ///     from one symbol to the next (6.5.8.1): its symbols are coded one after the other in one stream.
    /// </summary>
    /// <remarks>
    ///     A pixel black in <paramref name="skip" /> is not coded and stays white (6.2.5.6, USESKIP): a halftone's
    ///     grid cells that fall outside the region.
    /// </remarks>
    public static Jbig2Bitmap Arithmetic(MqDecoder coder, byte[] contexts, int width, int height, int template, bool typicalPrediction,
        ReadOnlySpan<sbyte> adaptive, Jbig2Budget budget, Jbig2Bitmap? skip = null)
    {
        var pixels = Templates[template];
        var dx = new int[pixels.Length];
        var dy = new int[pixels.Length];
        for (var i = 0; i < pixels.Length; i++)
        {
            var (x, y) = pixels[i];
            (dx[i], dy[i]) = x == Adaptive ? (adaptive[2 * y], adaptive[2 * y + 1]) : (x, y);
        }

        var bitmap = new Jbig2Bitmap(width, height);
        var typical = false;
        for (var y = 0; y < height; y++)
        {
            if (typicalPrediction)
            {
                typical ^= coder.Decode(ref contexts[TypicalContexts[template]]) != 0;
                if (typical)
                {
                    // A typical row is the row above it; the first row's is all white, as the bitmap starts.
                    if (y > 0)
                        bitmap.CopyRow(y - 1, y);
                    budget.Row();
                    continue;
                }
            }

            for (var x = 0; x < width; x++)
            {
                if (skip is not null && skip.Get(x, y) != 0)
                    continue;
                var context = 0;
                for (var i = 0; i < dx.Length; i++)
                    context |= bitmap.Get(x + dx[i], y + dy[i]) << i;
                if (coder.Decode(ref contexts[context]) != 0)
                    bitmap.SetBlack(x, y);
            }

            budget.Row();
        }

        return bitmap;
    }

    /// <summary>
    ///     Decodes a region coded with MMR (6.2.6): Group 4 lines, 1 for black as JBIG2 has it. The rows past an end of
    ///     block, or past the data, stay white.
    /// </summary>
    public static Jbig2Bitmap Mmr(ReadOnlyMemory<byte> data, int width, int height, Jbig2Budget budget)
    {
        var bitmap = new Jbig2Bitmap(width, height);
        if (width == 0)
            return bitmap;
        var decoder = new CcittDecoder(data, width);
        for (var y = 0; y < height; y++)
        {
            if (!decoder.ReadLine(bitmap.Row(y)))
                break;
            budget.Row();
        }

        return bitmap;
    }
}
