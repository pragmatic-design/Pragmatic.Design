using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Drawing;

/// <summary>
///     Wherever the rasterizer skips the search for overlaps, the search would have found none (#1098). A skipped row that
///     overlaps is drawn by the accumulation, which winds it to the wrong area, so every certificate that lets a row skip is
///     held against the search itself, on random polylines, dashes and fills.
/// </summary>
public class ASkippedRowHasNoOverlapTests
{
    private const int Size = 96;
    private const int Cases = 400;

    [Fact]
    public void A_stroked_polyline_skips_no_row_that_overlaps()
    {
        var random = new Random(1098);
        var skipped = 0;
        for (var n = 0; n < Cases; n++)
        {
            var path = Polyline(random, random.Next(2, 7), random.Next(4) == 0);
            skipped += SkippedRows(Stroked(path, Style(random, dashed: false)), FillRule.NonZero, $"polyline {n}");
        }

        skipped.Should().BeGreaterThan(0, "the cases must reach a row that is skipped, or nothing was held against the search");
    }

    [Fact]
    public void A_dashed_stroke_skips_no_row_that_overlaps()
    {
        var random = new Random(1099);
        var skipped = 0;
        for (var n = 0; n < Cases; n++)
        {
            var path = random.Next(3) == 0
                ? new VectorPath().AddEllipse(Size / 2f, Size / 2f, 10 + 30 * random.NextSingle(), 10 + 30 * random.NextSingle())
                : Curve(random);
            skipped += SkippedRows(Stroked(path, Style(random, dashed: true)), FillRule.NonZero, $"dashes {n}");
        }

        skipped.Should().BeGreaterThan(0, "the cases must reach a row that is skipped, or nothing was held against the search");
    }

    [Theory]
    [InlineData(FillRule.NonZero)]
    [InlineData(FillRule.EvenOdd)]
    public void A_fill_skips_no_row_that_overlaps(FillRule rule)
    {
        var random = new Random(1100 + (int)rule);
        var skipped = 0;
        for (var n = 0; n < Cases; n++)
        {
            var path = new VectorPath();
            var shapes = random.Next(1, 4);
            for (var s = 0; s < shapes; s++)
            {
                switch (random.Next(3))
                {
                    case 0:
                        path.AddEllipse(Coordinate(random), Coordinate(random), 2 + 20 * random.NextSingle(), 2 + 20 * random.NextSingle());
                        break;
                    case 1:
                        path.AddRectangle(Coordinate(random), Coordinate(random), 1 + 30 * random.NextSingle(), 1 + 30 * random.NextSingle());
                        break;
                    default:
                        AddPolygon(path, Points(random, random.Next(3, 8)));
                        break;
                }
            }

            skipped += SkippedRows(Filled(path), rule, $"fill {n}");
        }

        skipped.Should().BeGreaterThan(0, "the cases must reach a row that is skipped, or nothing was held against the search");
    }

    [Fact]
    public void The_shortcut_of_a_row_and_the_certificates_each_skip_rows()
    {
        // Each way of skipping is reached by the cases above, or the tests hold nothing against it.
        var random = new Random(1101);
        var (shortcuts, skipped) = (0, 0);
        for (var n = 0; n < Cases; n++)
        {
            var path = random.Next(2) == 0 ? Polyline(random, random.Next(2, 7), false) : Curve(random);
            var (s, k) = Rows(Stroked(path, Style(random, dashed: random.Next(2) == 0)), FillRule.NonZero, $"case {n}");
            (shortcuts, skipped) = (shortcuts + s, skipped + k);
        }

        shortcuts.Should().BeGreaterThan(0, "the shortcut of a row must fire on some row");
        skipped.Should().BeGreaterThan(0, "a certificate must skip some row");
    }

    // The number of rows skipped by a certificate. Every row is searched anyway: one a certificate skips may not overlap, and
    // where the shortcut of a row says clean the search must agree.
    private static int SkippedRows(EdgeList edges, FillRule rule, string because) => Rows(edges, rule, because).Skipped;

    private static (int Shortcuts, int Skipped) Rows(EdgeList edges, FillRule rule, string because)
    {
        using (edges)
        {
            if (edges.Count == 0)
                return (0, 0);

            var runs = edges.RowsToSearch(out var everyRow);
            var lines = edges.Lines;
            var overlap = OverlapCoverage.Rent(edges.Count);
            try
            {
                var active = new int[edges.Count];
                var (shortcuts, skipped) = (0, 0);
                for (var y = 0; y < edges.Height; y++)
                {
                    var live = 0;
                    for (var i = 0; i < lines.Length; i++)
                    {
                        if (lines[i].Y0 < y + 1 && lines[i].Y1 > y)
                            active[live++] = i;
                    }

                    if (live == 0)
                        continue;
                    overlap.Collect(lines, active.AsSpan(0, live), y);
                    var searched = overlap.Overlaps(y, rule, shortcut: false);
                    var answered = overlap.Overlaps(y, rule);
                    answered.Should().Be(searched, $"{because}, row {y}: the shortcut must answer as the search does");
                    if (!searched && overlap.Untangled(y))
                        shortcuts++;

                    if (everyRow || InRuns(runs, y))
                        continue;
                    searched.Should().BeFalse($"{because}, row {y} is skipped");
                    skipped++;
                }

                return (shortcuts, skipped);
            }
            finally
            {
                overlap.Return();
            }
        }
    }

    private static bool InRuns(ReadOnlySpan<int> runs, int y)
    {
        for (var i = 0; i < runs.Length; i += 2)
        {
            if (runs[i] <= y && y < runs[i + 1])
                return true;
        }

        return false;
    }

    private static EdgeList Stroked(VectorPath path, StrokeStyle style)
    {
        var edges = EdgeList.Rent(Size, Size);
        var scratch = StrokeScratch.Rent();
        try
        {
            var pattern = new float[style.Dashes?.Count ?? 0];
            for (var i = 0; i < pattern.Length; i++)
                pattern[i] = style.Dashes![i];
            var tolerance = ImageDrawing.CurveTolerance;
            var lines = scratch.Lines;
            PathFlattener.Polylines(path, pattern.Length > 0 ? tolerance / 10 : tolerance, lines);
            if (pattern.Length > 0)
                lines = Dasher.Dash(lines, pattern, style.DashOffset, tolerance - tolerance / 10, scratch);
            Stroker.Stroke(lines, style, tolerance, edges, scratch);
            return edges;
        }
        finally
        {
            scratch.Return();
        }
    }

    private static EdgeList Filled(VectorPath path)
    {
        var edges = EdgeList.Rent(Size, Size);
        PathFlattener.Flatten(path, ImageDrawing.CurveTolerance, edges);
        return edges;
    }

    private static StrokeStyle Style(Random random, bool dashed)
    {
        var width = 0.5f + 10 * random.NextSingle();
        var style = new StrokeStyle(width)
        {
            Join = (LineJoin)random.Next(3),
            Cap = (LineCap)random.Next(3),
            MiterLimit = 1 + 6 * random.NextSingle(),
        };
        if (dashed)
        {
            var on = 1 + 20 * random.NextSingle();
            style = style with { Dashes = [on, on * (0.3f + random.NextSingle())], DashOffset = 10 * random.NextSingle() };
        }

        return style;
    }

    private static Vector2[] Points(Random random, int points)
    {
        var result = new Vector2[points];
        for (var i = 0; i < points; i++)
            result[i] = new Vector2(Coordinate(random), Coordinate(random));
        return result;
    }

    private static VectorPath Polyline(Random random, int points, bool closed)
    {
        var path = new VectorPath();
        var vertices = Points(random, points);
        path.MoveTo(vertices[0].X, vertices[0].Y);
        for (var i = 1; i < vertices.Length; i++)
            path.LineTo(vertices[i].X, vertices[i].Y);
        if (closed)
            path.Close();
        return path;
    }

    private static VectorPath Curve(Random random) =>
        new VectorPath().MoveTo(Coordinate(random), Coordinate(random))
            .CubicTo(Coordinate(random), Coordinate(random), Coordinate(random), Coordinate(random), Coordinate(random), Coordinate(random));

    private static void AddPolygon(VectorPath path, Vector2[] vertices)
    {
        path.MoveTo(vertices[0].X, vertices[0].Y);
        for (var i = 1; i < vertices.Length; i++)
            path.LineTo(vertices[i].X, vertices[i].Y);
        path.Close();
    }

    private static float Coordinate(Random random) => 8 + (Size - 16) * random.NextSingle();
}
