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
    public void A_contour_that_turns_both_ways_and_goes_down_and_up_once_cannot_overlap()
    {
        // A notch cut into its right side: its two chains, from the top down, never change sides.
        Survey(Closed([new(10, 10), new(50, 10), new(30, 20), new(50, 40), new(10, 40)])).Should().BeFalse();
    }

    [Fact]
    public void A_contour_that_goes_back_and_forth_along_both_axes_may_overlap()
    {
        // A C turned a little: simple, but the survey cannot tell, and leaves it to the search.
        Survey(Closed(TurnedC)).Should().BeTrue();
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

    [Fact]
    public void A_crescent_that_turns_both_ways_but_goes_down_and_up_once_cannot_overlap()
    {
        // The band of a dash along a curve: its outer side turns one way, its inner side the other.
        var outer = Enumerable.Range(0, 9).Select(k => Arc(new Vector2(40, 40), 30, -0.6f + 1.2f * k / 8));
        var inner = Enumerable.Range(0, 9).Select(k => Arc(new Vector2(40, 40), 22, 0.6f - 1.2f * k / 8));
        Survey(Closed([.. outer, .. inner])).Should().BeFalse();
    }

    [Fact]
    public void A_crescent_lying_on_its_side_cannot_overlap()
    {
        // The same band turned a quarter: it goes left and right once, up and down more often.
        var outer = Enumerable.Range(0, 9).Select(k => Arc(new Vector2(40, 40), 30, MathF.PI / 2 - 0.6f + 1.2f * k / 8));
        var inner = Enumerable.Range(0, 9).Select(k => Arc(new Vector2(40, 40), 22, MathF.PI / 2 + 0.6f - 1.2f * k / 8));
        Survey(Closed([.. outer, .. inner])).Should().BeFalse();
    }

    [Fact]
    public void A_contour_that_goes_down_and_up_once_but_whose_sides_cross_may_overlap()
    {
        // Down the left from the top to (0, 4), then across to (10, 8): the right side, from (10, 4) to the bottom, is crossed.
        Survey(Closed([new(5, 0), new(0, 4), new(10, 8), new(5, 12), new(10, 4)])).Should().BeTrue();
    }

    [Fact]
    public void Two_contours_within_a_pixel_put_only_the_rows_both_reach_to_the_search()
    {
        // A tall square and, beside it, a short one: the rows of the short one, and a row either side, are searched.
        var survey = new ContourSurvey();
        foreach (var (from, to) in (ReadOnlySpan<(Vector2, Vector2)>)[.. Closed([new(10, 10), new(20, 10), new(20, 60), new(10, 60)]),
                     .. Closed([new(20.5f, 30.2f), new(30, 30.2f), new(30, 35.6f), new(20.5f, 35.6f)])])
            survey.Add(from, to);

        var runs = survey.RowsToSearch(out var everyRow);
        everyRow.Should().BeFalse();
        runs.ToArray().Should().Equal(29, 37);
    }

    [Fact]
    public void A_contour_declared_simple_is_taken_at_its_word()
    {
        var survey = new ContourSurvey();
        survey.DeclareSimple();
        foreach (var (from, to) in Closed(TurnedC))
            survey.Add(from, to);
        survey.RowsToSearch(out var everyRow).Length.Should().Be(0);
        everyRow.Should().BeFalse();
    }

    [Fact]
    public void A_declaration_not_followed_by_a_new_contour_is_dropped()
    {
        // The declaration comes while a contour is open, and the next line continues it: no contour is vouched for.
        var points = Closed(TurnedC);
        var survey = new ContourSurvey();
        survey.Add(points[0].Item1, points[0].Item2);
        survey.DeclareSimple();
        foreach (var (from, to) in points.AsSpan(1))
            survey.Add(from, to);
        survey.RowsToSearch(out _).Length.Should().BeGreaterThan(0);
    }

    private static Vector2[] TurnedC =>
    [
        .. ((Vector2[])[new(10, 10), new(50, 10), new(50, 20), new(20, 20), new(20, 30), new(50, 30), new(50, 40), new(10, 40)])
        .Select(p => Vector2.Transform(p, Matrix3x2.CreateRotation(0.3f, new Vector2(30, 25)))),
    ];

    private static Vector2 Arc(Vector2 centre, float radius, float angle) => centre + radius * new Vector2(MathF.Cos(angle), MathF.Sin(angle));

    private static bool Survey(IEnumerable<(Vector2 From, Vector2 To)> lines)
    {
        var survey = new ContourSurvey();
        foreach (var (from, to) in lines)
            survey.Add(from, to);
        return survey.RowsToSearch(out var everyRow).Length > 0 || everyRow;
    }

    private static (Vector2, Vector2)[] Polygon(Vector2 centre, float radius, int sides) =>
        Closed([.. Enumerable.Range(0, sides).Select(k => centre + radius * new Vector2(MathF.Cos(2 * MathF.PI * k / sides), MathF.Sin(2 * MathF.PI * k / sides)))]);

    private static (Vector2, Vector2)[] Closed(Vector2[] points) =>
        [.. points.Select((point, k) => (point, points[(k + 1) % points.Length]))];
}
