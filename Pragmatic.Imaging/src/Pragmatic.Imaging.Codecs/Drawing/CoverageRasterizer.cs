using System.Buffers;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     The anti-aliased coverage of a path, by exact area: each line adds, to each pixel of each row it crosses, the signed
///     area it leaves to its right there, and a running sum along the row turns those into how much of each pixel the
///     path covers, wound as many times as the sum says. This is the accumulation rasterizer of font-rs (Raph Levien,
///     2016), with an active list of lines so only the rows a path reaches are touched, and the fill rule applied to the
///     sum. It is exact while a pixel holds no crossing of two lines; where one does, the winding is shared out by area.
/// </summary>
internal static class CoverageRasterizer
{
    public static void Fill<TSink>(EdgeList edges, FillRule rule, ref TSink sink) where TSink : struct, ICoverageSink
    {
        var count = edges.Count;
        if (count == 0)
            return;

        var lines = edges.Lines;
        lines.Sort(static (a, b) => a.Y0.CompareTo(b.Y0));
        var width = edges.Width;
        var accumulation = ArrayPool<float>.Shared.Rent(width + 2);
        var coverage = ArrayPool<float>.Shared.Rent(width);
        var active = ArrayPool<int>.Shared.Rent(count);
        try
        {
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
                var kept = 0;
                for (var i = 0; i < live; i++)
                {
                    ref readonly var line = ref lines[active[i]];
                    Deposit(line, y, width, accumulation, ref left, ref right);
                    if (line.Y1 > y + 1)
                        active[kept++] = active[i];
                }

                live = kept;
                if (right < 0)
                    continue;

                var last = Math.Min(right, width - 1);
                var sum = 0f;
                for (var x = left; x <= last; x++)
                {
                    sum += accumulation[x];
                    coverage[x - left] = Wound(sum, rule);
                }

                accumulation.AsSpan(left, right - left + 1).Clear();
                if (last >= left)
                    sink.Row(y, left, coverage.AsSpan(0, last - left + 1));
            }
        }
        finally
        {
            ArrayPool<float>.Shared.Return(accumulation);
            ArrayPool<float>.Shared.Return(coverage);
            ArrayPool<int>.Shared.Return(active);
        }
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

        var xa = Math.Clamp(line.X0 + (top - line.Y0) * line.Slope, 0f, width);
        var xb = Math.Clamp(line.X0 + (bottom - line.Y0) * line.Slope, 0f, width);
        var height = (bottom - top) * line.Winding;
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
