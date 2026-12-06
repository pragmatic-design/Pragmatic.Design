using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Drawing;

/// <summary>
///     <see cref="ContourSurvey" /> lets the rasterizer skip the search for overlaps only where none can be (#1098): a
///     wrong "no" would draw an overlap by the accumulation again, a wrong "yes" only costs the search.
/// </summary>
public class AContourSurveyFindsWhereAPathCanOverlapTests
{
    [Fact]
    public void A_convex_polygon_cannot_overlap()
    {
        Survey(Polygon(new Vector2(30, 30), 20, 64)).Should().BeFalse();
    }

    [Fact]
    public void Two_convex_polygons_further_apart_than_a_pixel_cannot_overlap()
    {
        Survey([.. Polygon(new Vector2(20, 20), 10, 32), .. Polygon(new Vector2(42, 20), 10, 32)]).Should().BeFalse();
    }

    [Fact]
    public void Two_convex_polygons_within_a_pixel_of_each_other_may_overlap()
    {
        Survey([.. Polygon(new Vector2(20, 20), 10, 32), .. Polygon(new Vector2(40.5f, 20), 10, 32)]).Should().BeTrue();
    }

    [Fact]
    public void A_star_that_turns_one_way_but_winds_twice_may_overlap()
    {
        var points = Enumerable.Range(0, 5)
            .Select(k => new Vector2(32 + 26 * MathF.Sin(k * 4 * MathF.PI / 5), 32 - 26 * MathF.Cos(k * 4 * MathF.PI / 5)))
            .ToArray();
        Survey(Closed(points)).Should().BeTrue();
    }

    [Fact]
    public void A_contour_that_turns_both_ways_may_overlap()
    {
        Survey(Closed([new(10, 10), new(50, 10), new(30, 20), new(50, 40), new(10, 40)])).Should().BeTrue();
    }

    [Fact]
    public void A_contour_that_comes_straight_back_along_itself_may_overlap()
    {
        Survey(Closed([new(10, 10), new(50, 40), new(30, 25)])).Should().BeTrue();
    }

    [Fact]
    public void A_contour_left_open_may_overlap()
    {
        Survey([(new Vector2(10, 10), new Vector2(50, 10)), (new Vector2(50, 10), new Vector2(30, 40))]).Should().BeTrue();
    }

    private static bool Survey(IEnumerable<(Vector2 From, Vector2 To)> lines)
    {
        var survey = ContourSurvey.Rent();
        try
        {
            foreach (var (from, to) in lines)
                survey.Add(from, to);
            return survey.MayOverlap();
        }
        finally
        {
            survey.Return();
        }
    }

    private static (Vector2, Vector2)[] Polygon(Vector2 centre, float radius, int sides) =>
        Closed([.. Enumerable.Range(0, sides).Select(k => centre + radius * new Vector2(MathF.Cos(2 * MathF.PI * k / sides), MathF.Sin(2 * MathF.PI * k / sides)))]);

    private static (Vector2, Vector2)[] Closed(Vector2[] points) =>
        [.. points.Select((point, k) => (point, points[(k + 1) % points.Length]))];
}
