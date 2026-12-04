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

    // A focal point at (15, 5) outside the end circle about (5, 5): the cone it makes opens to the left, and the pixel at
    // (18, 5), behind the focal point, is on no circle of it.
    private const string Cone = """<radialGradient id="g" gradientUnits="userSpaceOnUse" cx="5" cy="5" r="2" fx="15" fy="5">""";

    [Fact]
    public void A_radial_gradient_leaves_nothing_where_no_circle_of_it_passes()
    {
        var body = $"""<defs>{Cone}<stop offset="0" stop-color="#ff0000"/><stop offset="1" stop-color="#00ff00"/></radialGradient></defs><rect width="20" height="10" fill="url(#g)"/>""";

        Draw(body, 18, 5).Should().Equal(Nothing);
        Draw(body, 2, 5)[3].Should().Be(255);
    }

    [Fact]
    public void A_gradient_of_one_stop_is_its_colour_everywhere() =>
        Draw($"""<defs>{Cone}<stop offset="0" stop-color="#00ff00"/></radialGradient></defs><rect width="20" height="10" fill="url(#g)"/>""", 18, 5)
            .Should().Equal(Green);

    [Fact]
    public void A_linear_gradient_of_no_length_is_its_last_colour() =>
        Draw("""<defs><linearGradient id="g" gradientUnits="userSpaceOnUse" x1="5" y1="5" x2="5" y2="5"><stop offset="0" stop-color="#ff0000"/><stop offset="1" stop-color="#00ff00"/></linearGradient></defs><rect width="20" height="10" fill="url(#g)"/>""", 10, 5)
            .Should().Equal(Green);

    // A clip path the size of the bounding box: what it keeps is where the box is.
    private const string BoxClip = """<defs><clipPath id="c" clipPathUnits="objectBoundingBox"><rect width="1" height="1"/></clipPath><rect id="r" width="5" height="10" fill="#00ff00"/></defs>""";

    [Fact]
    public void A_group_s_bounding_box_reaches_its_rightmost_child() =>
        Draw(BoxClip + """<g clip-path="url(#c)"><rect width="5" height="10" fill="#ff0000"/><rect x="15" width="5" height="10" fill="#00ff00"/></g>""", 17, 5)
            .Should().Equal(Green);

    [Fact]
    public void A_group_s_bounding_box_takes_its_children_s_transforms() =>
        Draw(BoxClip + """<g clip-path="url(#c)"><rect width="5" height="10" fill="#00ff00" transform="translate(15)"/></g>""", 17, 5)
            .Should().Equal(Green);

    [Fact]
    public void A_use_s_bounding_box_is_where_its_x_and_y_place_it() =>
        Draw(BoxClip + """<use href="#r" x="15" clip-path="url(#c)"/>""", 17, 5).Should().Equal(Green);

    [Fact]
    public void A_clip_path_in_bounding_box_units_leaves_nothing_of_an_element_with_no_area() =>
        Draw(BoxClip + """<line x1="0" y1="5" x2="20" y2="5" stroke="#00ff00" stroke-width="4" clip-path="url(#c)"/>""", 10, 5)
            .Should().Equal(Nothing);

    [Fact]
    public void Opacity_inside_a_clip_path_changes_nothing() =>
        Draw("""<defs><rect id="s" width="20" height="10"/><clipPath id="h"><use href="#s" opacity="0.5"/></clipPath></defs><rect width="20" height="10" fill="#00ff00" clip-path="url(#h)"/>""", 10, 5)
            .Should().Equal(Green);

    [Fact]
    public void A_file_in_the_encoding_its_declaration_names_draws_as_its_utf8_twin()
    {
        // The suite's own test of this draws its Cyrillic in a font other than Noto Sans, so it is checked here instead.
        const string drawing = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 120 40"><text x="4" y="30" font-family="Noto Sans" font-size="24">Привет</text></svg>""";
        var cyrillic = System.Text.CodePagesEncodingProvider.Instance.GetEncoding(1251)!;
        var declared = cyrillic.GetBytes("""<?xml version="1.0" encoding="windows-1251"?>""" + drawing);
        var utf8 = Encoding.UTF8.GetBytes("""<?xml version="1.0" encoding="UTF-8"?>""" + drawing);

        using var expected = SvgDecoder.Decode(utf8);
        using var image = SvgDecoder.Decode(declared);

        expected.Pixels.ToArray().Count(b => b != 0).Should().BeGreaterThan(0);
        image.Pixels.ToArray().Should().Equal(expected.Pixels.ToArray());
    }

    [Fact]
    public void A_root_of_no_width_without_a_view_box_draws_nothing_at_another_size()
    {
        using var image = SvgDecoder.Decode(Svg("""<rect width="10" height="10" fill="#00ff00"/>""", """width="0" height="10" """), 8, 8);

        image.Pixels.ToArray().Should().OnlyContain(b => b == 0);
        Pixel(image, 4, 4).Should().Equal(Nothing);
    }
}
