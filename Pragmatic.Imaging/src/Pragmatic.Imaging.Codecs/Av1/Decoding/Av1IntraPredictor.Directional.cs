// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
using System.Buffers.Binary;
using System.Runtime.Intrinsics;

namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>The directional predictors of <c>reconintra.c</c>, by zone, and the recursive filter intra predictor.</summary>
internal static partial class Av1IntraPredictor
{
    /// <summary><c>mode_to_angle_map</c>: the angle of each directional mode, before its delta.</summary>
    public static ReadOnlySpan<byte> ModeAngle => [0, 90, 180, 45, 135, 113, 157, 203, 67, 0, 0, 0, 0];

    /// <summary><c>dr_intra_derivative</c>: the step along an edge, in 1/64 of a sample, by angle.</summary>
    /// <remarks>
    ///     An array and not a <see cref="ReadOnlySpan{T}" /> property: a span of a type wider than a byte is read from a
    ///     fresh copy in a Debug build, and the encoder's mode search predicts with this table for every candidate.
    /// </remarks>
    private static readonly short[] Derivative =
    [
        0, 0, 0, 1023, 0, 0, 547, 0, 0, 372, 0, 0, 0, 0, 273, 0, 0, 215, 0, 0, 178, 0, 0, 151, 0, 0, 132, 0, 0, 116, 0, 0,
        102, 0, 0, 0, 90, 0, 0, 80, 0, 0, 71, 0, 0, 64, 0, 0, 57, 0, 0, 51, 0, 0, 45, 0, 0, 0, 40, 0, 0, 35, 0, 0, 31, 0,
        0, 27, 0, 0, 23, 0, 0, 19, 0, 0, 15, 0, 0, 0, 0, 11, 0, 0, 7, 0, 0, 3, 0, 0,
    ];

    /// <summary><c>av1_filter_intra_taps</c>: for each of the five modes, the seven taps of each of a 4x2 patch's samples.</summary>
    private static ReadOnlySpan<sbyte> FilterTaps =>
    [
        -6, 10, 0, 0, 0, 12, 0, -5, 2, 10, 0, 0, 9, 0, -3, 1, 1, 10, 0, 7, 0, -3, 1, 1, 2, 10, 5, 0,
        -4, 6, 0, 0, 0, 2, 12, -3, 2, 6, 0, 0, 2, 9, -3, 2, 2, 6, 0, 2, 7, -3, 1, 2, 2, 6, 3, 5,
        -10, 16, 0, 0, 0, 10, 0, -6, 0, 16, 0, 0, 6, 0, -4, 0, 0, 16, 0, 4, 0, -2, 0, 0, 0, 16, 2, 0,
        -10, 16, 0, 0, 0, 0, 10, -6, 0, 16, 0, 0, 0, 6, -4, 0, 0, 16, 0, 0, 4, -2, 0, 0, 0, 16, 0, 2,
        -8, 8, 0, 0, 0, 16, 0, -8, 0, 8, 0, 0, 16, 0, -8, 0, 0, 8, 0, 16, 0, -8, 0, 0, 0, 8, 16, 0,
        -4, 4, 0, 0, 0, 0, 16, -4, 0, 4, 0, 0, 0, 16, -4, 0, 0, 4, 0, 0, 16, -4, 0, 0, 0, 4, 0, 16,
        -2, 8, 0, 0, 0, 10, 0, -1, 3, 8, 0, 0, 6, 0, -1, 2, 3, 8, 0, 4, 0, 0, 1, 2, 3, 8, 2, 0,
        -1, 4, 0, 0, 0, 3, 10, -1, 3, 4, 0, 0, 4, 6, -1, 2, 3, 4, 0, 4, 4, -1, 2, 2, 3, 4, 3, 3,
        -12, 14, 0, 0, 0, 14, 0, -10, 0, 14, 0, 0, 12, 0, -9, 0, 0, 14, 0, 11, 0, -8, 0, 0, 0, 14, 10, 0,
        -10, 12, 0, 0, 0, 0, 14, -9, 1, 12, 0, 0, 0, 12, -8, 0, 0, 12, 0, 1, 11, -7, 0, 0, 1, 12, 1, 9,
    ];

    /// <summary><c>dr_predictor</c>: the zone of <paramref name="angle" />, or V and H at 90 and 180.</summary>
    public static void Directional(
        Span<byte> dst, int stride, int w, int h, ReadOnlySpan<byte> above, ReadOnlySpan<byte> left, bool upsampleAbove,
        bool upsampleLeft, int angle)
    {
        if (angle == 90)
        {
            Vertical(dst, stride, w, h, above);
            return;
        }

        if (angle == 180)
        {
            Horizontal(dst, stride, w, h, left);
            return;
        }

        int dx = angle < 90 ? Derivative[angle] : angle < 180 ? Derivative[180 - angle] : 1;
        int dy = angle > 90 && angle < 180 ? Derivative[angle - 90] : angle > 180 ? Derivative[270 - angle] : 1;
        if (angle < 90)
            ZoneOne(dst, stride, w, h, above, upsampleAbove ? 1 : 0, dx);
        else if (angle < 180)
            ZoneTwo(dst, stride, w, h, above, left, upsampleAbove ? 1 : 0, upsampleLeft ? 1 : 0, dx, dy);
        else
            ZoneThree(dst, stride, w, h, left, upsampleLeft ? 1 : 0, dy);
    }

    /// <summary><c>av1_dr_prediction_z1_c</c>: from the row above alone.</summary>
    private static void ZoneOne(Span<byte> dst, int stride, int w, int h, ReadOnlySpan<byte> above, int upsample, int dx)
    {
        var maxBase = (w + h - 1) << upsample;
        var fracBits = 6 - upsample;
        var x = dx;
        for (var r = 0; r < h; r++, x += dx)
        {
            var row = dst[(r * stride)..];
            var b = x >> fracBits;
            var shift = ((x << upsample) & 0x3f) >> 1;
            if (b >= maxBase)
            {
                for (var i = r; i < h; i++)
                    dst.Slice(i * stride, w).Fill(above[Origin + maxBase]);
                return;
            }

            if (upsample == 0)
            {
                var reached = Math.Min(w, maxBase - b);
                Blend(above, Origin + b, shift, row[..reached]);
                row[reached..w].Fill(above[Origin + maxBase]);
                continue;
            }

            for (var c = 0; c < w; c++, b += 1 << upsample)
            {
                row[c] = b < maxBase
                    ? (byte)((above[Origin + b] * (32 - shift) + above[Origin + b + 1] * shift + 16) >> 5)
                    : above[Origin + maxBase];
            }
        }
    }

    /// <summary><c>av1_dr_prediction_z2_c</c>: from the row above where the line reaches it, the column to the left otherwise.</summary>
    private static void ZoneTwo(
        Span<byte> dst, int stride, int w, int h, ReadOnlySpan<byte> above, ReadOnlySpan<byte> left, int upsampleAbove,
        int upsampleLeft, int dx, int dy)
    {
        var minBaseX = -(1 << upsampleAbove);
        for (var r = 0; r < h; r++)
        {
            // Along a row x grows with c, so the samples taken from the left come first and those from above after; from
            // above, the step is whole samples and the fraction the same for the rest of the row.
            var c = 0;
            for (; c < w; c++)
            {
                var x = (c << 6) - (r + 1) * dx;
                if (x >> (6 - upsampleAbove) >= minBaseX)
                    break;
                var y = (r << 6) - (c + 1) * dy;
                var baseY = y >> (6 - upsampleLeft);
                var shift = ((y * (1 << upsampleLeft)) & 0x3f) >> 1;
                var value = left[Origin + baseY] * (32 - shift) + left[Origin + baseY + 1] * shift;
                dst[r * stride + c] = (byte)((value + 16) >> 5);
            }

            if (c == w)
                continue;
            var from = (c << 6) - (r + 1) * dx;
            var aboveShift = ((from * (1 << upsampleAbove)) & 0x3f) >> 1;
            var baseX = from >> (6 - upsampleAbove);
            if (upsampleAbove == 0)
            {
                Blend(above, Origin + baseX, aboveShift, dst.Slice((r * stride) + c, w - c));
                continue;
            }

            for (; c < w; c++, baseX += 2)
            {
                var value = above[Origin + baseX] * (32 - aboveShift) + above[Origin + baseX + 1] * aboveShift;
                dst[r * stride + c] = (byte)((value + 16) >> 5);
            }
        }
    }

    // Each sample of row the blend (edge[b] * (32 - shift) + edge[b + 1] * shift + 16) >> 5, b stepping by one from
    // first: whole integers, so sixteen or eight at a time give what one at a time does.
    private static void Blend(ReadOnlySpan<byte> edge, int first, int shift, Span<byte> row)
    {
        var c = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            var keep = Vector128.Create((ushort)(32 - shift));
            var take = Vector128.Create((ushort)shift);
            var round = Vector128.Create((ushort)16);
            for (; c + 16 <= row.Length && first + c + 17 <= edge.Length; c += 16)
            {
                var (aLow, aHigh) = Vector128.Widen(Vector128.Create(edge.Slice(first + c, 16)));
                var (bLow, bHigh) = Vector128.Widen(Vector128.Create(edge.Slice(first + c + 1, 16)));
                var low = ((aLow * keep) + (bLow * take) + round) >> 5;
                var high = ((aHigh * keep) + (bHigh * take) + round) >> 5;
                Vector128.Narrow(low, high).CopyTo(row[c..]);
            }

            for (; c + 8 <= row.Length && first + c + 9 <= edge.Length; c += 8)
            {
                var a = Vector128.WidenLower(Vector128.CreateScalarUnsafe(BinaryPrimitives.ReadUInt64LittleEndian(edge[(first + c)..])).AsByte());
                var b = Vector128.WidenLower(Vector128.CreateScalarUnsafe(BinaryPrimitives.ReadUInt64LittleEndian(edge[(first + c + 1)..])).AsByte());
                var blended = ((a * keep) + (b * take) + round) >> 5;
                BinaryPrimitives.WriteUInt64LittleEndian(row[c..], Vector128.Narrow(blended, blended).AsUInt64().ToScalar());
            }
        }

        for (; c < row.Length; c++)
            row[c] = (byte)((edge[first + c] * (32 - shift) + edge[first + c + 1] * shift + 16) >> 5);
    }

    /// <summary><c>av1_dr_prediction_z3_c</c>: from the column to the left alone.</summary>
    private static void ZoneThree(Span<byte> dst, int stride, int w, int h, ReadOnlySpan<byte> left, int upsample, int dy)
    {
        var maxBase = (w + h - 1) << upsample;
        var fracBits = 6 - upsample;
        var y = dy;
        for (var c = 0; c < w; c++, y += dy)
        {
            var b = y >> fracBits;
            var shift = ((y << upsample) & 0x3f) >> 1;
            for (var r = 0; r < h; r++, b += 1 << upsample)
            {
                dst[r * stride + c] = b < maxBase
                    ? (byte)((left[Origin + b] * (32 - shift) + left[Origin + b + 1] * shift + 16) >> 5)
                    : left[Origin + maxBase];
            }
        }
    }

    /// <summary>
    ///     <c>av1_filter_intra_predictor_c</c>: 4x2 patches in raster order, each from the seven samples above and to the
    ///     left of it, which earlier patches may have predicted.
    /// </summary>
    public static void FilterIntra(Span<byte> dst, int stride, int w, int h, ReadOnlySpan<byte> above, ReadOnlySpan<byte> left, int mode)
    {
        const int side = 33;
        Span<byte> buffer = stackalloc byte[side * side];
        for (var r = 0; r < h; r++)
            buffer[(r + 1) * side] = left[Origin + r];
        above.Slice(Origin - 1, w + 1).CopyTo(buffer);

        var taps = FilterTaps.Slice(mode * 56, 56);
        for (var r = 1; r < h + 1; r += 2)
        for (var c = 1; c < w + 1; c += 4)
        {
            int p0 = buffer[(r - 1) * side + c - 1], p1 = buffer[(r - 1) * side + c], p2 = buffer[(r - 1) * side + c + 1];
            int p3 = buffer[(r - 1) * side + c + 2], p4 = buffer[(r - 1) * side + c + 3];
            int p5 = buffer[r * side + c - 1], p6 = buffer[(r + 1) * side + c - 1];
            for (var k = 0; k < 8; k++)
            {
                var t = taps.Slice(k * 7, 7);
                var sum = t[0] * p0 + t[1] * p1 + t[2] * p2 + t[3] * p3 + t[4] * p4 + t[5] * p5 + t[6] * p6;
                buffer[(r + (k >> 2)) * side + c + (k & 3)] = (byte)Math.Clamp((sum + 8) >> 4, 0, 255);
            }
        }

        for (var r = 0; r < h; r++)
            buffer.Slice((r + 1) * side + 1, w).CopyTo(dst[(r * stride)..]);
    }
}
