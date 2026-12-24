// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     The parts of libaom's <c>cdef_block.c</c> that both ends of the codec run: the window a 64x64 unit's blocks read, the
///     direction of an 8x8 luma block, and the filter of one block. The decoder applies it (<see cref="Av1Cdef" />); the
///     encoder runs the same filter to choose the strengths it signals, so what it measures is what the decoder shows.
/// </summary>
/// <param name="window">The unit's samples laid out by <see cref="FillWindow" />.</param>
/// <param name="damping">The plane's damping: the frame's, less one for chroma.</param>
/// <param name="secondary">The secondary strength, the same for every block of the plane.</param>
internal readonly struct Av1CdefKernel(short[] window, int damping, int secondary)
{
    /// <summary><c>CDEF_VERY_LARGE</c>.</summary>
    public const int VeryLarge = 30000;

    /// <summary>The farthest a tap reaches, in rows or columns.</summary>
    public const int Border = 2;

    /// <summary>The row length of a window: a 64-sample unit and its border on each side.</summary>
    public const int WindowStride = 64 + (2 * Border);

    /// <summary>The samples a window holds.</summary>
    public const int WindowLength = WindowStride * WindowStride;

    /// <summary><c>cdef_directions</c> as (row, column) steps, the two taps of each of the 8 directions.</summary>
    private static readonly int[] DirectionRows = [-1, -2, 0, -1, 0, 0, 0, 1, 1, 2, 1, 2, 1, 2, 1, 2];

    private static readonly int[] DirectionCols = [1, 2, 1, 2, 1, 2, 1, 2, 1, 2, 0, 1, 0, 0, 0, -1];

    private static readonly int[] DivTable = [0, 840, 420, 280, 210, 168, 140, 120, 105];

    /// <summary>
    ///     The unit's samples with <see cref="Border" /> around them, as libaom's <c>cdef_prepare_fb</c> lays them out: what
    ///     lies past the decoded area is <see cref="VeryLarge" />, so the filter reads every tap without a bounds check.
    /// </summary>
    public static void FillWindow(
        short[] window, byte[] source, int stride, int originX, int originY, int width, int height, int limitX, int limitY)
    {
        var all = window.AsSpan();
        for (var r = 0; r < height + (2 * Border); r++)
        {
            var y = originY - Border + r;
            var line = all.Slice(r * WindowStride, width + (2 * Border));
            if (y < 0 || y >= limitY)
            {
                line.Fill(VeryLarge);
                continue;
            }

            var first = originX - Border;
            var from = Math.Max(first, 0);
            var to = Math.Min(originX + width + Border, limitX);
            line[..(from - first)].Fill(VeryLarge);
            var samples = source.AsSpan((y * stride) + from, Math.Max(to - from, 0));
            for (var x = 0; x < samples.Length; x++)
                line[from - first + x] = samples[x];
            line[(from - first + samples.Length)..].Fill(VeryLarge);
        }
    }

    /// <summary><c>adjust_strength</c>: a strongly directional block is filtered harder.</summary>
    public static int AdjustStrength(int strength, int variance)
    {
        var i = variance >> 6 != 0 ? Math.Min(31 - int.LeadingZeroCount(variance >> 6), 12) : 0;
        return variance != 0 ? ((strength * (4 + i)) + 8) >> 4 : 0;
    }

    /// <summary><c>cdef_find_dir_c</c> at 8 bits: the direction of an 8x8 luma block, and how strongly it shows.</summary>
    public static int FindDirection(byte[] samples, int stride, int top, int left, out int variance)
    {
        Span<int> cost = stackalloc int[8];
        Span<int> partial = stackalloc int[8 * 15];
        partial.Clear();
        for (var i = 0; i < 8; i++)
        for (var j = 0; j < 8; j++)
        {
            var x = samples[((top + i) * stride) + left + j] - 128;
            partial[(0 * 15) + i + j] += x;
            partial[(1 * 15) + i + (j / 2)] += x;
            partial[(2 * 15) + i] += x;
            partial[(3 * 15) + 3 + i - (j / 2)] += x;
            partial[(4 * 15) + 7 + i - j] += x;
            partial[(5 * 15) + 3 - (i / 2) + j] += x;
            partial[(6 * 15) + j] += x;
            partial[(7 * 15) + (i / 2) + j] += x;
        }

        cost.Clear();
        for (var i = 0; i < 8; i++)
        {
            cost[2] += partial[(2 * 15) + i] * partial[(2 * 15) + i];
            cost[6] += partial[(6 * 15) + i] * partial[(6 * 15) + i];
        }

        cost[2] *= DivTable[8];
        cost[6] *= DivTable[8];
        for (var i = 0; i < 7; i++)
        {
            cost[0] += ((partial[i] * partial[i]) + (partial[14 - i] * partial[14 - i])) * DivTable[i + 1];
            cost[4] += ((partial[(4 * 15) + i] * partial[(4 * 15) + i]) + (partial[(4 * 15) + 14 - i] * partial[(4 * 15) + 14 - i]))
                       * DivTable[i + 1];
        }

        cost[0] += partial[7] * partial[7] * DivTable[8];
        cost[4] += partial[(4 * 15) + 7] * partial[(4 * 15) + 7] * DivTable[8];
        for (var i = 1; i < 8; i += 2)
        {
            for (var j = 0; j < 5; j++)
                cost[i] += partial[(i * 15) + 3 + j] * partial[(i * 15) + 3 + j];
            cost[i] *= DivTable[8];
            for (var j = 0; j < 3; j++)
                cost[i] += ((partial[(i * 15) + j] * partial[(i * 15) + j]) + (partial[(i * 15) + 10 - j] * partial[(i * 15) + 10 - j]))
                           * DivTable[(2 * j) + 2];
        }

        var bestCost = 0;
        var best = 0;
        for (var i = 0; i < 8; i++)
        {
            if (cost[i] <= bestCost)
                continue;
            bestCost = cost[i];
            best = i;
        }

        variance = (bestCost - cost[(best + 4) & 7]) >> 10;
        return best;
    }

    /// <summary>
    ///     <c>cdef_filter_block_internal</c> on the block whose first sample is at <paramref name="at" /> in the window,
    ///     written to <paramref name="destination" />. Eight samples at once, as libaom's <c>cdef_block_simd.h</c>
    ///     filters them: a row of an 8-wide block, or two rows of a 4-wide one. Every value fits 16 bits, so the result
    ///     is the scalar filter's sample for sample.
    /// </summary>
    public void FilterBlock(Span<byte> destination, int destinationStride, int at, int width, int height, int primary, int direction)
    {
        var enablePrimary = primary != 0;
        var enableSecondary = secondary != 0;
        var clip = enablePrimary && enableSecondary;
        var primaryTap0 = Vector128.Create((short)((primary & 1) == 0 ? 4 : 3));
        var primaryTap1 = Vector128.Create((short)((primary & 1) == 0 ? 2 : 3));
        var primaryShift = Shift(primary);
        var secondaryShift = Shift(secondary);
        var primaryThreshold = Vector128.Create((short)primary);
        var secondaryThreshold = Vector128.Create((short)secondary);
        var large = Vector128.Create((short)VeryLarge);
        int p0 = Offset(direction, 0), p1 = Offset(direction, 1);
        int a0 = Offset((direction + 2) & 7, 0), a1 = Offset((direction + 2) & 7, 1);
        int b0 = Offset((direction + 6) & 7, 0), b1 = Offset((direction + 6) & 7, 1);
        ref var origin = ref MemoryMarshal.GetArrayDataReference(window);
        var rowsAtOnce = width == 8 ? 1 : 2;
        for (var i = 0; i < height; i += rowsAtOnce)
        {
            var k = at + (i * WindowStride);
            var center = Load(ref origin, k, width);
            var sum = Vector128<short>.Zero;
            var max = center;
            var min = center;
            if (enablePrimary)
            {
                var x0 = Load(ref origin, k + p0, width);
                var x1 = Load(ref origin, k - p0, width);
                var x2 = Load(ref origin, k + p1, width);
                var x3 = Load(ref origin, k - p1, width);
                sum += primaryTap0 * (Constrain(x0 - center, primaryThreshold, primaryShift)
                                      + Constrain(x1 - center, primaryThreshold, primaryShift));
                sum += primaryTap1 * (Constrain(x2 - center, primaryThreshold, primaryShift)
                                      + Constrain(x3 - center, primaryThreshold, primaryShift));
                if (clip)
                {
                    Extend(x0, large, ref min, ref max);
                    Extend(x1, large, ref min, ref max);
                    Extend(x2, large, ref min, ref max);
                    Extend(x3, large, ref min, ref max);
                }
            }

            if (enableSecondary)
            {
                var s0 = Load(ref origin, k + a0, width);
                var s1 = Load(ref origin, k - a0, width);
                var s2 = Load(ref origin, k + b0, width);
                var s3 = Load(ref origin, k - b0, width);
                var t0 = Load(ref origin, k + a1, width);
                var t1 = Load(ref origin, k - a1, width);
                var t2 = Load(ref origin, k + b1, width);
                var t3 = Load(ref origin, k - b1, width);
                if (clip)
                {
                    Extend(s0, large, ref min, ref max);
                    Extend(s1, large, ref min, ref max);
                    Extend(s2, large, ref min, ref max);
                    Extend(s3, large, ref min, ref max);
                    Extend(t0, large, ref min, ref max);
                    Extend(t1, large, ref min, ref max);
                    Extend(t2, large, ref min, ref max);
                    Extend(t3, large, ref min, ref max);
                }

                var near = Constrain(s0 - center, secondaryThreshold, secondaryShift) + Constrain(s1 - center, secondaryThreshold, secondaryShift)
                           + Constrain(s2 - center, secondaryThreshold, secondaryShift) + Constrain(s3 - center, secondaryThreshold, secondaryShift);
                sum += near + near;
                sum += Constrain(t0 - center, secondaryThreshold, secondaryShift) + Constrain(t1 - center, secondaryThreshold, secondaryShift)
                       + Constrain(t2 - center, secondaryThreshold, secondaryShift) + Constrain(t3 - center, secondaryThreshold, secondaryShift);
            }

            // center + ((8 + sum - (sum < 0)) >> 4): the comparison is -1 where it holds.
            var value = center + Vector128.ShiftRightArithmetic(sum + Vector128.Create((short)8)
                + Vector128.LessThan(sum, Vector128<short>.Zero), 4);
            if (clip)
                value = Vector128.Min(Vector128.Max(value, min), max);
            // The scalar filter's (byte) cast: the low byte of each sample.
            var bytes = Vector128.Narrow(value, value).AsByte().GetLower();
            if (width == 8)
            {
                bytes.StoreUnsafe(ref MemoryMarshal.GetReference(destination.Slice(i * destinationStride, 8)));
            }
            else
            {
                var both = bytes.AsUInt64().ToScalar();
                Unsafe.WriteUnaligned(ref MemoryMarshal.GetReference(destination.Slice(i * destinationStride, 4)), (uint)both);
                Unsafe.WriteUnaligned(ref MemoryMarshal.GetReference(destination.Slice((i + 1) * destinationStride, 4)), (uint)(both >> 32));
            }
        }
    }

    /// <summary>Eight samples from <paramref name="k" />: one row of an 8-wide block, or two rows of a 4-wide one.</summary>
    private static Vector128<short> Load(ref short origin, int k, int width) =>
        width == 8
            ? Vector128.LoadUnsafe(ref origin, (nuint)k)
            : Vector128.Create(Vector64.LoadUnsafe(ref origin, (nuint)k), Vector64.LoadUnsafe(ref origin, (nuint)(k + WindowStride)));

    /// <summary>The window offset of the <paramref name="k" />th tap of a direction.</summary>
    private static int Offset(int direction, int k) =>
        (DirectionRows[(direction * 2) + k] * WindowStride) + DirectionCols[(direction * 2) + k];

    /// <summary><c>constrain</c>'s shift for a strength: zero strength never reaches it.</summary>
    private int Shift(int threshold) =>
        threshold == 0 ? 0 : Math.Max(0, damping - (31 - int.LeadingZeroCount(threshold)));

    /// <summary>The bounds a tap widens: <see cref="VeryLarge" /> takes no part in the maximum.</summary>
    private static void Extend(Vector128<short> tap, Vector128<short> large, ref Vector128<short> min, ref Vector128<short> max)
    {
        max = Vector128.Max(max, Vector128.ConditionalSelect(Vector128.Equals(tap, large), max, tap));
        min = Vector128.Min(min, tap);
    }

    /// <summary><c>constrain</c>, with its shift worked out once per block.</summary>
    private static Vector128<short> Constrain(Vector128<short> difference, Vector128<short> threshold, int shift)
    {
        var magnitude = Vector128.Abs(difference);
        var value = Vector128.Min(Vector128.Max(threshold - Vector128.ShiftRightArithmetic(magnitude, shift), Vector128<short>.Zero), magnitude);
        return Vector128.ConditionalSelect(Vector128.LessThan(difference, Vector128<short>.Zero), -value, value);
    }
}
