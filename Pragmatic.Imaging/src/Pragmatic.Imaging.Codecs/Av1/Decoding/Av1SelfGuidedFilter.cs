// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     The self-guided loop restoration filter at 8 bits, libaom's <c>av1_apply_selfguided_restoration_c</c>. Up to two
///     guided box filters, of radius 2 and 1, each blend a sample with its local mean; the results are projected back onto
///     the sample with the coded weights. The radius-2 pass computes its box statistics on every other row only, so the
///     result depends on where the stripe starts, and the caller filters one stripe at a time.
/// </summary>
internal static class Av1SelfGuidedFilter
{
    private const int Border = 3;
    private const int ProjectionBits = 7;
    private const int RestorationBits = 4;
    private const int GuidedBits = 8;

    /// <summary><c>av1_sgr_params</c>: the two radii and the two scales of each parameter set.</summary>
    private static readonly int[] Radius0 = [2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 0, 0, 0, 0, 2, 2];

    private static readonly int[] Radius1 = [1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 0, 0];
    private static readonly int[] Scale0 = [140, 112, 93, 80, 70, 58, 47, 37, 30, 25, -1, -1, -1, -1, 56, 22];
    private static readonly int[] Scale1 = [3236, 2158, 1618, 1438, 1295, 1177, 1079, 996, 925, 863, 2589, 1618, 1177, 925, -1, -1];

    /// <summary><c>av1_x_by_xplus1</c>, with 0 mapped to 1.</summary>
    private static readonly int[] XByXPlus1 =
    [
        1, 128, 171, 192, 205, 213, 219, 224, 228, 230, 233, 235, 236, 238, 239,
        240, 241, 242, 243, 243, 244, 244, 245, 245, 246, 246, 247, 247, 247, 247,
        248, 248, 248, 248, 249, 249, 249, 249, 249, 250, 250, 250, 250, 250, 250,
        250, 251, 251, 251, 251, 251, 251, 251, 251, 251, 251, 252, 252, 252, 252,
        252, 252, 252, 252, 252, 252, 252, 252, 252, 252, 252, 252, 252, 253, 253,
        253, 253, 253, 253, 253, 253, 253, 253, 253, 253, 253, 253, 253, 253, 253,
        253, 253, 253, 253, 253, 253, 253, 253, 253, 253, 253, 253, 254, 254, 254,
        254, 254, 254, 254, 254, 254, 254, 254, 254, 254, 254, 254, 254, 254, 254,
        254, 254, 254, 254, 254, 254, 254, 254, 254, 254, 254, 254, 254, 254, 254,
        254, 254, 254, 254, 254, 254, 254, 254, 254, 254, 254, 254, 254, 254, 254,
        254, 254, 254, 254, 254, 254, 254, 254, 254, 254, 254, 254, 254, 254, 254,
        254, 254, 254, 254, 254, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255,
        255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255,
        255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255,
        255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255,
        255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255,
        255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255,
        256,
    ];

    /// <summary><c>av1_one_by_x</c>: 4096 / n, rounded.</summary>
    private static readonly int[] OneByX =
        [4096, 2048, 1365, 1024, 819, 683, 585, 512, 455, 410, 372, 341, 315, 293, 273, 256, 241, 228, 216, 205, 195, 186, 178, 171, 164];

    /// <summary>
    ///     Filters a <paramref name="width" /> x <paramref name="height" /> stripe. <paramref name="window" /> holds it with 3
    ///     samples of context on every side; <paramref name="coefficients" /> are the parameter set and the two coded
    ///     projection weights. <paramref name="scratch" /> holds the box statistics and both passes'
    ///     results, <see cref="ScratchLength" /> values.
    /// </summary>
    public static void Filter(ReadOnlySpan<byte> window, int windowStride, int width, int height,
        ReadOnlySpan<int> coefficients, Span<byte> destination, int destinationStride, Span<int> scratch)
    {
        var set = coefficients[0];
        var r0 = Radius0[set];
        var r1 = Radius1[set];
        int xq0, xq1;
        if (r0 == 0)
        {
            xq0 = 0;
            xq1 = (1 << ProjectionBits) - coefficients[2];
        }
        else if (r1 == 0)
        {
            xq0 = coefficients[1];
            xq1 = 0;
        }
        else
        {
            xq0 = coefficients[1];
            xq1 = (1 << ProjectionBits) - xq0 - coefficients[2];
        }

        // The two passes share the box statistics, one after the other, and keep their results apart.
        var box = (height + 2) * (width + 2);
        var statistics = scratch[..(2 * box)];
        var first = scratch.Slice(2 * box, width * height);
        var second = scratch.Slice(2 * box + width * height, width * height);
        if (r0 > 0)
            Pass(window, windowStride, width, height, r0, Scale0[set], fast: true, statistics, first);
        if (r1 > 0)
            Pass(window, windowStride, width, height, r1, Scale1[set], fast: false, statistics, second);
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var u = window[(y + Border) * windowStride + x + Border] << RestorationBits;
            var v = u << ProjectionBits;
            if (r0 > 0)
                v += xq0 * (first[y * width + x] - u);
            if (r1 > 0)
                v += xq1 * (second[y * width + x] - u);
            var w = (short)((v + (1 << (ProjectionBits + RestorationBits - 1))) >> (ProjectionBits + RestorationBits));
            destination[y * destinationStride + x] = (byte)Math.Clamp((int)w, 0, 255);
        }
    }

    /// <summary>
    ///     One guided pass, <c>selfguided_restoration_fast_internal</c> or <c>selfguided_restoration_internal</c>: the
    ///     filtered stripe into <paramref name="filtered" />, scaled by <c>SGRPROJ_RST_BITS</c>.
    /// </summary>
    private static void Pass(ReadOnlySpan<byte> window, int windowStride, int width, int height, int radius, int scale, bool fast,
        Span<int> statistics, Span<int> filtered)
    {
        // A and B cover the stripe with one sample of border, at (y + 1, x + 1). The fast pass fills every other row,
        // and reads no other.
        var stride = width + 2;
        var a = statistics[..((height + 2) * stride)];
        var b = statistics[((height + 2) * stride)..];
        var n = (2 * radius + 1) * (2 * radius + 1);
        var side = 2 * radius + 1;

        // The box sums as libaom's integral images give them: each column's sum over the box's rows, kept as the box
        // moves down, then a running sum along the row. Column i is the window's column i + firstColumn.
        var firstColumn = Border - 1 - radius;
        Span<int> columnSums = stackalloc int[width + 2 + 2 * radius];
        Span<int> columnSquares = stackalloc int[columnSums.Length];
        columnSums.Clear();
        columnSquares.Clear();
        for (var dy = -radius; dy <= radius; dy++)
            AddRow(window, (dy - 1 + Border) * windowStride + firstColumn, columnSums, columnSquares, 1);
        var step = fast ? 2 : 1;
        for (var y = -1; y < height + 1; y += step)
        {
            int sum = 0, squares = 0;
            for (var i = 0; i < side - 1; i++)
            {
                sum += columnSums[i];
                squares += columnSquares[i];
            }

            for (var x = -1; x < width + 1; x++)
            {
                sum += columnSums[x + side];
                squares += columnSquares[x + side];
                Statistics(a, b, (y + 1) * stride + x + 1, sum, squares, n, scale);
                sum -= columnSums[x + 1];
                squares -= columnSquares[x + 1];
            }

            if (y + step >= height + 1)
                break;
            for (var s = 1; s <= step; s++)
            {
                AddRow(window, (y + s + radius + Border) * windowStride + firstColumn, columnSums, columnSquares, 1);
                AddRow(window, (y + s - radius - 1 + Border) * windowStride + firstColumn, columnSums, columnSquares, -1);
            }
        }

        Combine(window, windowStride, width, height, fast, a, b, filtered);
    }

    /// <summary>Adds (or with <paramref name="sign" /> -1 removes) one window row to the column sums.</summary>
    private static void AddRow(ReadOnlySpan<byte> window, int at, Span<int> sums, Span<int> squares, int sign)
    {
        var row = window.Slice(at, sums.Length);
        for (var i = 0; i < row.Length; i++)
        {
            int sample = row[i];
            sums[i] += sign * sample;
            squares[i] += sign * sample * sample;
        }
    }

    /// <summary>A and B at one position, from its box's sum and sum of squares.</summary>
    private static void Statistics(Span<int> a, Span<int> b, int at, int sum, int squares, int n, int scale)
    {
        // libaom computes these in 32-bit unsigned arithmetic, and so does this.
        var p = (uint)squares * (uint)n < (uint)sum * (uint)sum ? 0u : (uint)squares * (uint)n - (uint)sum * (uint)sum;
        var z = (p * (uint)scale + (1u << 19)) >> 20;
        var blend = XByXPlus1[Math.Min(z, 255u)];
        a[at] = blend;
        b[at] = (int)(((uint)(256 - blend) * (uint)sum * (uint)OneByX[n - 1] + (1u << 11)) >> 12);
    }

    /// <summary>The filtered stripe from A and B, each weighted over its neighbours as the pass defines.</summary>
    private static void Combine(ReadOnlySpan<byte> window, int windowStride, int width, int height, bool fast,
        ReadOnlySpan<int> a, ReadOnlySpan<int> b, Span<int> filtered)
    {
        var stride = width + 2;
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var k = (y + 1) * stride + x + 1;
            int weightA, weightB, shift;
            if (!fast)
            {
                weightA = (a[k] + a[k - 1] + a[k + 1] + a[k - stride] + a[k + stride]) * 4
                          + (a[k - 1 - stride] + a[k - 1 + stride] + a[k + 1 - stride] + a[k + 1 + stride]) * 3;
                weightB = (b[k] + b[k - 1] + b[k + 1] + b[k - stride] + b[k + stride]) * 4
                          + (b[k - 1 - stride] + b[k - 1 + stride] + b[k + 1 - stride] + b[k + 1 + stride]) * 3;
                shift = GuidedBits + 5 - RestorationBits;
            }
            else if ((y & 1) == 0)
            {
                weightA = (a[k - stride] + a[k + stride]) * 6
                          + (a[k - 1 - stride] + a[k - 1 + stride] + a[k + 1 - stride] + a[k + 1 + stride]) * 5;
                weightB = (b[k - stride] + b[k + stride]) * 6
                          + (b[k - 1 - stride] + b[k - 1 + stride] + b[k + 1 - stride] + b[k + 1 + stride]) * 5;
                shift = GuidedBits + 5 - RestorationBits;
            }
            else
            {
                weightA = a[k] * 6 + (a[k - 1] + a[k + 1]) * 5;
                weightB = b[k] * 6 + (b[k - 1] + b[k + 1]) * 5;
                shift = GuidedBits + 4 - RestorationBits;
            }

            var v = weightA * window[(y + Border) * windowStride + x + Border] + weightB;
            filtered[y * width + x] = (v + (1 << (shift - 1))) >> shift;
        }
    }

    /// <summary>The scratch a block filters in: A and B with their border, then each pass's result.</summary>
    public static int ScratchLength(int width, int height) => 2 * (height + 2) * (width + 2) + 2 * width * height;
}
