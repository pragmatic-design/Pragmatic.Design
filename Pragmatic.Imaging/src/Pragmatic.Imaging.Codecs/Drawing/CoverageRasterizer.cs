using System.Buffers;
using System.Numerics;
using System.Runtime.Intrinsics;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     The anti-aliased coverage of a path, by exact area: each line adds, to each pixel of each row it crosses, the signed
///     area it leaves to its right there, and a running sum along the row turns those into how much of each pixel the
///     path covers, wound as many times as the sum says. This is the accumulation rasterizer of font-rs (Raph Levien,
///     2016), with an active list of lines so only the rows a path reaches are touched, and the fill rule applied to the
///     sum. That is exact while the winding inside each pixel stays within 0 and one sign of 1; a row where the path overlaps
///     itself is drawn by the exact area the rule covers instead (<see cref="OverlapCoverage" />).
/// </summary>
internal static class CoverageRasterizer
{
    public static void Fill<TSink>(EdgeList edges, FillRule rule, ref TSink sink) where TSink : struct, ICoverageSink
    {
        var count = edges.Count;
        if (count == 0)
            return;

        var width = edges.Width;
        var sorted = ArrayPool<EdgeLine>.Shared.Rent(count);
        var accumulation = ArrayPool<float>.Shared.Rent(width + 2);
        var coverage = ArrayPool<float>.Shared.Rent(width);
        var active = ArrayPool<int>.Shared.Rent(count);
        // Only the rows where two parts of the path can share a pixel are searched for overlaps.
        var runs = edges.RowsToSearch(out var everyRow);
        var anyRow = everyRow || runs.Length > 0;
        var run = 0;
        var overlap = anyRow ? OverlapCoverage.Rent(count) : default;
        try
        {
            var lines = sorted.AsSpan(0, count);
            ByRow(edges.Lines, edges.Height, lines);
            accumulation.AsSpan(0, width + 2).Clear();
            var bottom = Math.Min((int)MathF.Ceiling(edges.Bottom), edges.Height);
            var next = 0;
            var live = 0;
            for (var y = (int)lines[0].Y0; y < bottom; y++)
            {
                while (next < count && lines[next].Y0 < y + 1)
                    active[live++] = next++;
                if (live == 0)
                {
                    // Nothing crosses this row: go straight to the next line's first.
                    if (next < count)
                        y = (int)lines[next].Y0 - 1;
                    continue;
                }

                var left = int.MaxValue;
                var right = -1;
                var union = false;
                var search = everyRow;
                if (!search && anyRow)
                {
                    while (run < runs.Length && runs[run + 1] <= y)
                        run += 2;
                    search = run < runs.Length && runs[run] <= y;
                }

                if (search)
                {
                    overlap.Collect(lines, active.AsSpan(0, live), y);
                    union = overlap.Overlaps(y, rule);
                }

                if (union)
                    overlap.DepositUnion(y, width, rule, accumulation, ref left, ref right);
                else if (search)
                    overlap.DepositCollected(width, accumulation, ref left, ref right);
                var kept = 0;
                for (var i = 0; i < live; i++)
                {
                    ref readonly var line = ref lines[active[i]];
                    if (!search)
                        Deposit(line, y, width, accumulation, ref left, ref right);
                    if (line.Y1 > y + 1)
                        active[kept++] = active[i];
                }

                live = kept;
                if (right < 0)
                    continue;

                var last = Math.Min(right, width - 1);
                if (last >= left)
                    Accumulate(accumulation.AsSpan(left, last - left + 1), coverage.AsSpan(0, last - left + 1), union ? FillRule.NonZero : rule);

                accumulation.AsSpan(left, right - left + 1).Clear();
                if (last >= left)
                    Emit(ref sink, y, left, coverage.AsSpan(0, last - left + 1));
            }
        }
        finally
        {
            ArrayPool<EdgeLine>.Shared.Return(sorted);
            ArrayPool<float>.Shared.Return(accumulation);
            ArrayPool<float>.Shared.Return(coverage);
            ArrayPool<int>.Shared.Return(active);
            if (anyRow)
                overlap.Return();
        }
    }

    // A row's coverage to the sink without the stretches of none in it: between the two sides of a ring, or two shapes of
    // one path, a row is mostly empty, and a pixel no path covers is one the sink would leave as it is. A stretch shorter
    // than Gap is sent along, since a call costs more than the sink's look at a few empty pixels. The coverage is never
    // below zero, so a vector equal to zero holds none.
    private const int Gap = 32;

    private static void Emit<TSink>(ref TSink sink, int y, int left, ReadOnlySpan<float> coverage) where TSink : struct, ICoverageSink
    {
        var start = 0;
        if (Vector.IsHardwareAccelerated)
        {
            var lanes = Vector<float>.Count;
            var x = 0;
            while (x + lanes <= coverage.Length)
            {
                if (new Vector<float>(coverage[x..]) != Vector<float>.Zero)
                {
                    x += lanes;
                    continue;
                }

                var end = x + lanes;
                while (end + lanes <= coverage.Length && new Vector<float>(coverage[end..]) == Vector<float>.Zero)
                    end += lanes;
                if (end - x >= Gap)
                {
                    if (x > start)
                        sink.Row(y, left + start, coverage[start..x]);
                    start = end;
                }

                x = end;
            }
        }

        if (coverage.Length > start)
            sink.Row(y, left + start, coverage[start..]);
    }

    // The lines in order of the row their top falls in, which is all the row loop needs: a line joins the active list on
    // that row, whatever its place among the lines that join with it. A counting sort, linear in the lines and the rows,
    // where a comparison sort of a glyph run's thousands of lines cost more than drawing them.
    private static void ByRow(ReadOnlySpan<EdgeLine> lines, int height, Span<EdgeLine> sorted)
    {
        var starts = ArrayPool<int>.Shared.Rent(height + 1);
        try
        {
            var counts = starts.AsSpan(0, height + 1);
            counts.Clear();
            foreach (ref readonly var line in lines)
                counts[(int)line.Y0 + 1]++;
            for (var row = 1; row <= height; row++)
                counts[row] += counts[row - 1];
            foreach (ref readonly var line in lines)
                sorted[counts[(int)line.Y0]++] = line;
        }
        finally
        {
            ArrayPool<int>.Shared.Return(starts);
        }
    }

    // The running sum of a row's cells and the coverage each sum winds to, four cells at a time: the sum within a vector by
    // two shifted adds, carried into the next by its last lane. The additions are grouped differently from one cell after
    // another, which moves a sum by a rounding of the float, far below what an 8-bit pixel shows.
    private static void Accumulate(ReadOnlySpan<float> cells, Span<float> coverage, FillRule rule)
    {
        var x = 0;
        var sum = 0f;
        if (Vector128.IsHardwareAccelerated && cells.Length >= Vector128<float>.Count)
        {
            var carry = Vector128<float>.Zero;
            // The coverage of a sum that stays at the carry: what four cells of nothing, the inside or the outside of a
            // shape between its edges, wind to.
            var held = Vector128<float>.Zero;
            for (; x + Vector128<float>.Count <= cells.Length; x += Vector128<float>.Count)
            {
                var v = Vector128.Create(cells.Slice(x, Vector128<float>.Count));
                if (v == Vector128<float>.Zero)
                {
                    held.CopyTo(coverage.Slice(x, Vector128<float>.Count));
                    continue;
                }

                // An index of 4 is out of the vector and reads 0: these are the cells shifted one and two lanes up.
                v += Vector128.Shuffle(v, Vector128.Create(4, 0, 1, 2));
                v += Vector128.Shuffle(v, Vector128.Create(4, 4, 0, 1));
                v += carry;
                carry = Vector128.Shuffle(v, Vector128.Create(3, 3, 3, 3));
                Wind(v, rule).CopyTo(coverage.Slice(x, Vector128<float>.Count));
                held = Wind(carry, rule);
            }

            sum = carry.ToScalar();
        }

        for (; x < cells.Length; x++)
        {
            sum += cells[x];
            coverage[x] = Wound(sum, rule);
        }
    }

    // Wound, four sums at once.
    private static Vector128<float> Wind(Vector128<float> sums, FillRule rule)
    {
        var winding = Vector128.Abs(sums);
        var one = Vector128<float>.One;
        if (rule == FillRule.NonZero)
            return Vector128.Min(winding, one);

        // winding % 2, exactly: the floor of a half is exact, and so is the difference of two floats this close.
        var two = Vector128.Create(2f);
        var folded = winding - two * Vector128.Floor(winding * Vector128.Create(0.5f));
        return Vector128.ConditionalSelect(Vector128.GreaterThan(folded, one), two - folded, folded);
    }

    private static float Wound(float sum, FillRule rule)
    {
        var winding = MathF.Abs(sum);
        if (rule == FillRule.NonZero)
            return MathF.Min(winding, 1f);
        var folded = winding % 2f;
        return folded > 1f ? 2f - folded : folded;
    }

    // The part of the line within row y, as font-rs's draw_line spreads it: the signed height it covers goes to the pixels
    // it passes through by the area left to the right of it in each, and what is left of the height to the pixel after.
    // The accumulation holds width + 2 cells: a line on the right edge puts what is left of its height in cell width, and
    // its first cell's neighbour may be one further.
    private static void Deposit(in EdgeLine line, int y, int width, float[] accumulation, ref int left, ref int right)
    {
        var top = MathF.Max(y, line.Y0);
        var bottom = MathF.Min(y + 1, line.Y1);
        if (!(bottom > top))
            return;

        Deposit(top, bottom, line.X0 + (top - line.Y0) * line.Slope, line.X0 + (bottom - line.Y0) * line.Slope, line.Winding, width,
            accumulation, ref left, ref right);
    }

    // The part of a line from top to bottom of one row, at xTop and xBottom there: what Deposit above spreads, for a part
    // already cut to the row.
    internal static void Deposit(float top, float bottom, float xTop, float xBottom, float winding, int width, float[] accumulation,
        ref int left, ref int right)
    {
        var xa = Math.Clamp(xTop, 0f, width);
        var xb = Math.Clamp(xBottom, 0f, width);
        var height = (bottom - top) * winding;
        var (x0, x1) = xa < xb ? (xa, xb) : (xb, xa);
        var x0Floor = MathF.Floor(x0);
        var first = (int)x0Floor;
        var x1Ceiling = MathF.Ceiling(x1);
        var end = (int)x1Ceiling;
        if (end <= first + 1)
        {
            var middle = 0.5f * (xa + xb) - x0Floor;
            accumulation[first] += height - height * middle;
            accumulation[first + 1] += height * middle;
            left = Math.Min(left, first);
            right = Math.Max(right, first + 1);
            return;
        }

        var inverse = 1f / (x1 - x0);
        var x0Fraction = x0 - x0Floor;
        var a0 = 0.5f * inverse * (1f - x0Fraction) * (1f - x0Fraction);
        var x1Fraction = x1 - x1Ceiling + 1f;
        var am = 0.5f * inverse * x1Fraction * x1Fraction;
        accumulation[first] += height * a0;
        if (end == first + 2)
        {
            accumulation[first + 1] += height * (1f - a0 - am);
        }
        else
        {
            var a1 = inverse * (1.5f - x0Fraction);
            accumulation[first + 1] += height * (a1 - a0);
            for (var x = first + 2; x < end - 1; x++)
                accumulation[x] += height * inverse;
            var a2 = a1 + (end - first - 3) * inverse;
            accumulation[end - 1] += height * (1f - a2 - am);
        }

        accumulation[end] += height * am;
        left = Math.Min(left, first);
        right = Math.Max(right, end);
    }
}
