// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     The Wiener loop restoration filter at 8 bits, libaom's <c>av1_wiener_convolve_add_src_c</c>: a separable 7-tap
///     filter whose centre tap carries an implicit +128, run horizontally into a 13-bit intermediate and then vertically.
/// </summary>
internal static class Av1WienerFilter
{
    /// <summary><c>WIENER_ROUND0_BITS</c>; the vertical pass rounds by the rest of the 14 filter bits.</summary>
    private const int Round0 = 3;

    private const int Round1 = 14 - Round0;
    private const int IntermediateLimit = (1 << (8 + 1 + 7 - Round0)) - 1;

    /// <summary>
    ///     Filters a <paramref name="width" /> x <paramref name="height" /> block. <paramref name="window" /> holds the block
    ///     with 3 samples of context on every side, <paramref name="windowStride" /> apart; <paramref name="coefficients" />
    ///     are the coded taps 0 to 2, vertical then horizontal. <paramref name="scratch" /> holds the intermediate,
    ///     <see cref="ScratchLength" /> values.
    /// </summary>
    public static void Filter(ReadOnlySpan<byte> window, int windowStride, int width, int height,
        ReadOnlySpan<int> coefficients, Span<byte> destination, int destinationStride, Span<int> scratch)
    {
        Span<int> horizontal = stackalloc int[7];
        Span<int> vertical = stackalloc int[7];
        Taps(coefficients[3..6], horizontal);
        Taps(coefficients[..3], vertical);

        var rows = height + 6;
        var intermediate = scratch[..ScratchLength(width, height)];
        for (var r = 0; r < rows; r++)
        {
            var line = window.Slice(r * windowStride, width + 6);
            for (var x = 0; x < width; x++)
            {
                var sum = (line[x + 3] << 7) + (1 << 14);
                for (var k = 0; k < 7; k++)
                    sum += line[x + k] * horizontal[k];
                intermediate[r * width + x] = Math.Clamp((sum + (1 << (Round0 - 1))) >> Round0, 0, IntermediateLimit);
            }
        }

        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var sum = (intermediate[(y + 3) * width + x] << 7) - (1 << (8 + Round1 - 1));
            for (var k = 0; k < 7; k++)
                sum += intermediate[(y + k) * width + x] * vertical[k];
            destination[y * destinationStride + x] = (byte)Math.Clamp((sum + (1 << (Round1 - 1))) >> Round1, 0, 255);
        }
    }

    /// <summary>The scratch a block filters in: its rows and the 6 of context, at 13 bits.</summary>
    public static int ScratchLength(int width, int height) => (height + 6) * width;

    /// <summary>The 7 symmetric taps from the 3 coded ones, as <c>read_wiener_filter</c> fills them.</summary>
    private static void Taps(ReadOnlySpan<int> coded, Span<int> taps)
    {
        taps[0] = taps[6] = coded[0];
        taps[1] = taps[5] = coded[1];
        taps[2] = taps[4] = coded[2];
        taps[3] = -2 * (coded[0] + coded[1] + coded[2]);
    }
}
