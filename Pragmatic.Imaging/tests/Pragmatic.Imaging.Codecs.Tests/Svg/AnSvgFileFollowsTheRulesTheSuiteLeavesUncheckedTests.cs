using System.Text;
using Pragmatic.Imaging.Codecs.Svg;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Svg;

/// <summary>
///     Rules no test of resvg's suite copied here would see broken: each was taken out of the renderer in turn, and every
///     reference still drew within its thresholds. Each is checked here on the pixels it decides.
/// </summary>
public class AnSvgFileFollowsTheRulesTheSuiteLeavesUncheckedTests
{
    private static readonly byte[] Green = [0, 255, 0, 255];
    private static readonly byte[] Black = [0, 0, 0, 255];
    private static readonly byte[] Nothing = [0, 0, 0, 0];

    private static byte[] Svg(string body, string root = """viewBox="0 0 20 10" """) =>
        Encoding.UTF8.GetBytes($"""<svg xmlns="http://www.w3.org/2000/svg" {root}>{body}</svg>""");

    private static byte[] Pixel(PixelBuffer image, int x, int y) => image.Row(y).Slice(x * 4, 4).ToArray();

    private static byte[] Draw(string body, int x, int y)
    {
        using var image = SvgDecoder.Decode(Svg(body));
        return Pixel(image, x, y);
    }

    [Fact]
    public void A_move_after_a_close_is_relative_to_the_start_of_the_closed_subpath()
    {
        const string path = """<path d="M 2 2 L 6 2 L 6 6 Z m 10 0 l 2 0 l 0 2 l -2 0 z" fill="#00ff00"/>""";

        Draw(path, 13, 3).Should().Equal(Green);
    }

    [Fact]
    public void A_transform_list_applies_its_last_transform_first()
    {
        const string rect = """<rect width="1" height="1" transform="translate(10 0) scale(2)" fill="#00ff00"/>""";

        Draw(rect, 11, 1).Should().Equal(Green);
    }

    [Fact]
    public void A_short_hex_colour_repeats_each_digit() =>
        Draw("""<rect width="20" height="10" fill="#f80"/>""", 10, 5).Should().Equal(255, 0x88, 0, 255);

    [Fact]
    public void A_child_selector_does_not_match_a_grandchild() =>
        Draw("""<style>svg > rect { fill: #ff0000 }</style><g><rect width="20" height="10"/></g>""", 10, 5).Should().Equal(Black);

    [Fact]
    public void First_child_does_not_match_a_second_child() =>
        Draw("""<style>rect:first-child { fill: #ff0000 }</style><g><g/><rect width="20" height="10"/></g>""", 10, 5).Should().Equal(Black);

    [Fact]
    public void A_selector_list_with_one_invalid_selector_is_dropped_whole() =>
        Draw("""<style>rect, rect ~ rect { fill: #ff0000 }</style><rect width="20" height="10"/>""", 10, 5).Should().Equal(Black);

    [Fact]
    public void Fill_is_inherited_from_a_group() =>
        Draw("""<g fill="#00ff00"><rect width="20" height="10"/></g>""", 10, 5).Should().Equal(Green);

    [Fact]
    public void A_polygon_strokes_the_edge_back_to_its_first_point()
    {
        // The closing edge runs from (18, 8) to (2, 2) and passes within a third of a pixel of this pixel's centre.
        var pixel = Draw("""<polygon points="2,2 18,2 18,8" fill="none" stroke="#00ff00" stroke-width="2"/>""", 10, 5);

        pixel[3].Should().BeGreaterThan(128);
    }

    [Fact]
    public void A_group_with_opacity_is_mixed_with_what_is_drawn_beneath_it()
    {
        const string body = """<rect width="20" height="10" fill="#ff0000"/><g opacity="0.5"><rect width="20" height="10" fill="#00ff00"/></g>""";

        Draw(body, 10, 5).Should().Equal(128, 128, 0, 255);
    }

    [Fact]
    public void Drawn_at_its_own_size_a_fractional_width_leaves_the_last_column_partly_covered()
    {
        using var image = SvgDecoder.Decode(Svg("""<rect width="10.5" height="10" fill="#00ff00"/>""", """width="10.5" height="10" """));

        image.Width.Should().Be(11);
        Pixel(image, 10, 5)[3].Should().BeInRange((byte)100, (byte)160);
    }

    [Fact]
    public void A_root_of_no_width_without_a_view_box_draws_nothing_at_another_size()
    {
        using var image = SvgDecoder.Decode(Svg("""<rect width="10" height="10" fill="#00ff00"/>""", """width="0" height="10" """), 8, 8);

        image.Pixels.ToArray().Should().OnlyContain(b => b == 0);
        Pixel(image, 4, 4).Should().Equal(Nothing);
    }
}
