using System.Text;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Imaging.Codecs.Svg;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Svg;

/// <summary>
///     Rules of drawing an <c>image</c> no test of resvg's suite copied here would see broken: each was taken out of the
///     renderer in turn, and every reference still drew within its thresholds. Each is checked here on the pixels it
///     decides.
/// </summary>
public class AnSvgImageIsPlacedAsTheRulesSayTests
{
    private static readonly byte[] Green = [0, 255, 0, 255];
    private static readonly byte[] Red = [255, 0, 0, 255];
    private static readonly byte[] Nothing = [0, 0, 0, 0];

    // A PNG of these pixels, one row.
    private static string Png(params byte[][] row)
    {
        using var image = new PixelBuffer(row.Length, 1);
        for (var x = 0; x < row.Length; x++)
            row[x].CopyTo(image.Pixels.Slice(x * 4, 4));
        using var stream = new MemoryStream();
        PngEncoder.Write(image, stream);
        return $"data:image/png;base64,{Convert.ToBase64String(stream.ToArray())}";
    }

    private static byte[] Draw(string body, int x, int y)
    {
        var file = Encoding.UTF8.GetBytes($"""<svg xmlns="http://www.w3.org/2000/svg" width="20" height="10">{body}</svg>""");
        using var image = SvgDecoder.Decode(file);
        return image.Row(y).Slice(x * 4, 4).ToArray();
    }

    [Fact]
    public void An_image_with_opacity_is_drawn_that_translucent() =>
        Draw($"""<image width="20" height="10" preserveAspectRatio="none" opacity="0.5" href="{Png(Green)}"/>""", 10, 5)[3]
            .Should().BeInRange((byte)126, (byte)129);

    [Fact]
    public void An_auto_width_and_height_are_the_image_s_own()
    {
        var body = $"""<image width="auto" height="auto" href="{Png(Green, Green, Green, Green)}"/>""";

        Draw(body, 2, 0).Should().Equal(Green);
        Draw(body, 6, 0).Should().Equal(Nothing);
        Draw(body, 2, 2).Should().Equal(Nothing);
    }

    [Fact]
    public void An_image_s_bounding_box_is_its_viewport() =>
        Draw($"""<defs><clipPath id="c" clipPathUnits="objectBoundingBox"><rect width="1" height="1"/></clipPath></defs><image x="10" width="10" height="10" preserveAspectRatio="none" clip-path="url(#c)" href="{Png(Green)}"/>""", 15, 5)
            .Should().Equal(Green);

    [Fact]
    public void A_stretched_image_repeats_its_edge_pixels_and_does_not_wrap()
    {
        var body = $"""<image width="20" height="10" preserveAspectRatio="none" href="{Png(Red, Green)}"/>""";

        Draw(body, 0, 5).Should().Equal(Red);
        Draw(body, 19, 5).Should().Equal(Green);
    }
}
