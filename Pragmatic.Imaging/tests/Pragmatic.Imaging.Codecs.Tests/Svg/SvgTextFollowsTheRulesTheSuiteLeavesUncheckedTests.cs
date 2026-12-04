using System.Text;
using Pragmatic.Imaging.Codecs.Svg;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Svg;

/// <summary>
///     Rules of text layout no test of resvg's suite copied here would see broken: each was taken out of the renderer in
///     turn, and every reference still drew within its thresholds. Each is checked here on the pixels it decides.
/// </summary>
public class SvgTextFollowsTheRulesTheSuiteLeavesUncheckedTests
{
    private const int Width = 120;
    private const int Height = 60;

    private static byte[] Draw(string body)
    {
        var file = Encoding.UTF8.GetBytes($"""<svg xmlns="http://www.w3.org/2000/svg" width="{Width}" height="{Height}">{body}</svg>""");
        using var image = SvgDecoder.Decode(file);
        return image.Pixels.ToArray();
    }

    // The rightmost column with any ink in rows top to bottom (exclusive), or -1.
    private static int InkRight(byte[] pixels, int top = 0, int bottom = Height)
    {
        for (var x = Width - 1; x >= 0; x--)
        {
            for (var y = top; y < bottom; y++)
            {
                if (pixels[(y * Width + x) * 4 + 3] != 0)
                    return x;
            }
        }

        return -1;
    }

    private static string Line(string attributes, string text = "Hamburg") =>
        $"""<text x="4" y="40" font-size="20" {attributes}>{text}</text>""";

    [Fact]
    public void Preserved_trailing_spaces_are_kept_and_move_an_end_anchored_line()
    {
        var spaced = Draw("""<text x="110" y="40" font-size="20" text-anchor="end" xml:space="preserve">A   </text>""");
        var bare = Draw("""<text x="110" y="40" font-size="20" text-anchor="end" xml:space="preserve">A</text>""");

        // Three spaces of Noto Sans at 20 pixels are about 15.6 pixels.
        InkRight(bare).Should().BeGreaterThan(100);
        InkRight(spaced).Should().BeLessThan(InkRight(bare) - 12);
    }

    [Fact]
    public void An_absolute_x_starts_a_chunk_that_is_anchored_on_its_own()
    {
        // The tspan moves down by dy, which starts no chunk, and back to x = 100, which does: it ends at 100 on its own.
        var pixels = Draw("""<text x="100" y="20" font-size="20" text-anchor="end">AAAA<tspan x="100" dy="25">i</tspan></text>""");

        InkRight(pixels, top: 30).Should().BeGreaterThan(94);
    }

    [Fact]
    public void An_em_of_spacing_is_the_element_s_font_size() =>
        Draw(Line("""letter-spacing="1em" """)).Should().Equal(Draw(Line("""letter-spacing="20" """)));

    [Fact]
    public void A_weight_of_500_draws_the_regular_face()
    {
        var normal = Draw(Line("""font-weight="normal" """));

        Draw(Line("""font-weight="500" """)).Should().Equal(normal);
        Draw(Line("""font-weight="600" """)).Should().NotEqual(normal);
    }

    [Fact]
    public void Lighter_than_bold_is_normal() =>
        Draw($"""<g font-weight="700">{Line("""font-weight="lighter" """)}</g>""").Should().Equal(Draw(Line("")));
}
