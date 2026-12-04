using System.Text;
using Pragmatic.Imaging.Codecs.Svg;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Svg;

/// <summary>
///     Rules of <c>filter</c> and <c>feGaussianBlur</c> no test of resvg's suite copied here would see broken: each was taken
///     out of the renderer in turn, and every reference still drew within its thresholds. Each is checked here on the
///     pixels it decides.
/// </summary>
public class SvgBlurFollowsTheRulesTheSuiteLeavesUncheckedTests
{
    private static readonly byte[] Nothing = [0, 0, 0, 0];

    private static PixelBuffer Decode(string body) =>
        SvgDecoder.Decode(Encoding.UTF8.GetBytes($"""<svg xmlns="http://www.w3.org/2000/svg" width="20" height="20">{body}</svg>"""));

    private static byte[] Draw(string body)
    {
        using var image = Decode(body);
        return image.Pixels.ToArray();
    }

    // A green square, drawn through a filter of these primitives.
    private static byte[] Filtered(string primitives) =>
        Draw($"""<defs><filter id="f">{primitives}</filter></defs><rect x="5" y="5" width="10" height="10" fill="#00ff00" filter="url(#f)"/>""");

    [Fact]
    public void A_filtered_element_is_blurred_whole_then_clipped_by_the_viewport_it_is_drawn_in()
    {
        using var image = Decode("""
            <defs><filter id="f"><feGaussianBlur stdDeviation="2"/></filter></defs>
            <svg width="10" height="20"><rect width="20" height="20" fill="#00ff00" filter="url(#f)"/></svg>
            """);

        // Next to the viewport's edge the square goes on: blurred before the clip, it is still solid there.
        image.Row(10).Slice(9 * 4, 4)[3].Should().BeGreaterThan(250);
        image.Row(10).Slice(12 * 4, 4).ToArray().Should().Equal(Nothing);
    }

    [Fact]
    public void A_filter_with_a_primitive_other_than_a_blur_draws_nothing() =>
        Filtered("""<feGaussianBlur stdDeviation="1"/><feOffset dx="1"/>""").Should().OnlyContain(b => b == 0);

    [Fact]
    public void A_named_result_is_the_input_that_names_it() =>
        Filtered("""<feGaussianBlur stdDeviation="0" result="sharp"/><feGaussianBlur stdDeviation="3"/><feGaussianBlur in="sharp" stdDeviation="0"/>""")
            .Should().Equal(Filtered("""<feGaussianBlur stdDeviation="0"/>"""));

    [Fact]
    public void A_primitive_without_an_input_takes_the_one_before_it() =>
        Filtered("""<feGaussianBlur stdDeviation="2"/><feGaussianBlur stdDeviation="0"/>""")
            .Should().Equal(Filtered("""<feGaussianBlur stdDeviation="2"/>"""));

    [Fact]
    public void A_negative_deviation_on_either_axis_blurs_neither() =>
        Filtered("""<feGaussianBlur stdDeviation="-1 3"/>""").Should().Equal(Filtered("""<feGaussianBlur stdDeviation="0"/>"""));

    // One opaque pixel in the middle of a row of 41, blurred along the row: the columns it reaches.
    private static (int Left, int Right) Reach(float deviation)
    {
        var pixels = new float[41 * 4];
        pixels[20 * 4 + 3] = 1;

        SvgBlur.Blur(pixels, 41, 1, deviation, 0);

        var reached = Enumerable.Range(0, 41).Where(x => pixels[x * 4 + 3] > 1e-6f).ToArray();
        return (reached[0], reached[^1]);
    }

    [Fact]
    public void Below_two_the_blur_is_the_gaussian_to_three_deviations() =>
        Reach(1f).Should().Be((17, 23));

    [Fact]
    public void An_even_box_width_is_offset_half_a_pixel_each_way()
    {
        // 2.93 x 3 x sqrt(2 pi) / 4 rounds to a box width of 6: boxes of 6, 6 and 7 pixels, eight columns each side.
        // With 2.5 for sqrt(2 pi) it would round to 5.
        Reach(2.93f).Should().Be((12, 28));
    }
}
