// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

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
        Span<int> line = stackalloc int[width + 6];
        for (var r = 0; r < rows; r++)
        {
            var samples = window.Slice(r * windowStride, width + 6);
            for (var x = 0; x < samples.Length; x++)
                line[x] = samples[x];
            Horizontal(line, horizontal, intermediate.Slice(r * width, width));
        }

        for (var y = 0; y < height; y++)
            Vertical(intermediate, width, y, vertical, destination.Slice(y * destinationStride, width));
    }

    /// <summary>One row of the horizontal pass, four columns at a time: every sum is the scalar one, in 32 bits.</summary>
    private static void Horizontal(ReadOnlySpan<int> line, ReadOnlySpan<int> taps, Span<int> output)
    {
        var x = 0;
        ref var start = ref MemoryMarshal.GetReference(line);
        var rounding = Vector128.Create((1 << 14) + (1 << (Round0 - 1)));
        var limit = Vector128.Create(IntermediateLimit);
        for (; x + 4 <= output.Length; x += 4)
        {
            var sum = rounding + (Vector128.LoadUnsafe(ref start, (nuint)(x + 3)) << 7);
            for (var k = 0; k < 7; k++)
                sum += Vector128.LoadUnsafe(ref start, (nuint)(x + k)) * taps[k];
            Vector128.Min(Vector128.Max(Vector128.ShiftRightArithmetic(sum, Round0), Vector128<int>.Zero), limit)
                .StoreUnsafe(ref MemoryMarshal.GetReference(output), (nuint)x);
        }

        for (; x < output.Length; x++)
        {
            var sum = (line[x + 3] << 7) + (1 << 14);
            for (var k = 0; k < 7; k++)
                sum += line[x + k] * taps[k];
            output[x] = Math.Clamp((sum + (1 << (Round0 - 1))) >> Round0, 0, IntermediateLimit);
        }
    }

    /// <summary>One row of the vertical pass, four columns at a time.</summary>
    private static void Vertical(ReadOnlySpan<int> intermediate, int width, int y, ReadOnlySpan<int> taps, Span<byte> output)
    {
        var x = 0;
        ref var start = ref MemoryMarshal.GetReference(intermediate);
        var rounding = Vector128.Create(-(1 << (8 + Round1 - 1)) + (1 << (Round1 - 1)));
        var top = Vector128.Create(255);
        for (; x + 4 <= width; x += 4)
        {
            var sum = rounding + (Vector128.LoadUnsafe(ref start, (nuint)((y + 3) * width + x)) << 7);
            for (var k = 0; k < 7; k++)
                sum += Vector128.LoadUnsafe(ref start, (nuint)((y + k) * width + x)) * taps[k];
            var value = Vector128.Min(Vector128.Max(Vector128.ShiftRightArithmetic(sum, Round1), Vector128<int>.Zero), top);
            var bytes = Vector128.Narrow(Vector128.Narrow(value, value), Vector128<short>.Zero).AsByte();
            Unsafe.WriteUnaligned(ref output[x], bytes.AsUInt32().ToScalar());
        }

        for (; x < width; x++)
        {
            var sum = (intermediate[(y + 3) * width + x] << 7) - (1 << (8 + Round1 - 1));
            for (var k = 0; k < 7; k++)
                sum += intermediate[(y + k) * width + x] * taps[k];
            output[x] = (byte)Math.Clamp((sum + (1 << (Round1 - 1))) >> Round1, 0, 255);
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
