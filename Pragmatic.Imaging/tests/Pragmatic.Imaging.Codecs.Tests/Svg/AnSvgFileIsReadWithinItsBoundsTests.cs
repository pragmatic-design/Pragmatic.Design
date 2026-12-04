using System.Text;
using Pragmatic.Imaging.Codecs.Svg;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Svg;

/// <summary>
///     What the suite's images do not show: which bytes are an SVG file, the size a file asks for, and the bounds a file
///     cannot make the renderer cross — nothing outside the bytes read, entities expanded only so far, a drawing that
///     multiplies itself refused.
/// </summary>
public class AnSvgFileIsReadWithinItsBoundsTests
{
    private static byte[] Svg(string body, string root = """viewBox="0 0 20 10" """) =>
        Encoding.UTF8.GetBytes($"""<svg xmlns="http://www.w3.org/2000/svg" {root}>{body}</svg>""");

    [Theory]
    [InlineData("""<svg xmlns="http://www.w3.org/2000/svg"/>""")]
    [InlineData("""  <?xml version="1.0"?><!-- drawn --><!DOCTYPE svg [ <!ENTITY a "b"> ]><svg xmlns="http://www.w3.org/2000/svg"/>""")]
    [InlineData("""<s:svg xmlns:s="http://www.w3.org/2000/svg"/>""")]
    public void A_file_whose_root_is_svg_is_one(string text) =>
        SvgDecoder.IsSvg(Encoding.UTF8.GetBytes(text)).Should().BeTrue();

    [Theory]
    [InlineData("""<html><svg xmlns="http://www.w3.org/2000/svg"/></html>""")]
    [InlineData("""<svgx xmlns="http://www.w3.org/2000/svg"/>""")]
    [InlineData("svg")]
    [InlineData("")]
    public void A_file_whose_root_is_not_svg_is_not_one(string text) =>
        SvgDecoder.IsSvg(Encoding.UTF8.GetBytes(text)).Should().BeFalse();

    [Fact]
    public void A_byte_order_mark_before_the_root_is_allowed() =>
        SvgDecoder.IsSvg([0xEF, 0xBB, 0xBF, .. Svg("")]).Should().BeTrue();

    [Theory]
    [InlineData("""width="30" height="12" """, 30, 12)]
    [InlineData("""width="1in" height="0.5in" """, 96, 48)]
    [InlineData("""viewBox="0 0 40 20" """, 40, 20)]
    [InlineData("""viewBox="0 0 40 20" width="50%" """, 20, 20)]
    [InlineData("""viewBox="0 0 40 20" width="80" """, 80, 40)]
    [InlineData("""viewBox="0 0 40 20" height="10" """, 20, 10)]
    [InlineData("", 100, 100)]
    [InlineData("""width="10.2" height="3.5" """, 11, 4)]
    public void The_size_is_the_one_the_root_asks_for(string root, int width, int height) =>
        SvgDecoder.Identify(Svg("", root)).Should().Be((width, height));

    [Fact]
    public void A_drawing_of_no_size_has_no_image_of_its_own_and_draws_nothing_at_another()
    {
        var file = Svg("""<rect width="10" height="10"/>""", """width="0" height="10" viewBox="0 0 10 10" """);

        var identify = () => SvgDecoder.Identify(file);
        identify.Should().Throw<ImageDecodeException>();
        using var image = SvgDecoder.Decode(file, 8, 8);
        image.Pixels.ToArray().Should().OnlyContain(b => b == 0);
    }

    [Fact]
    public void Drawn_at_its_own_size_it_is_drawn_as_at_that_size_given()
    {
        var file = Svg("""<circle cx="10" cy="5" r="4" fill="teal" stroke="navy"/>""");

        using var own = SvgDecoder.Decode(file);
        using var given = SvgDecoder.Decode(file, 20, 10);

        own.Pixels.ToArray().Should().Equal(given.Pixels.ToArray());
    }

    [Fact]
    public void A_drawing_scales_with_the_size_it_is_drawn_at()
    {
        var file = Svg("""<rect x="10" width="10" height="10" fill="#ff0000"/>""");

        using var image = SvgDecoder.Decode(file, 200, 100);

        Pixel(image, 50, 50).Should().Equal(0, 0, 0, 0);
        Pixel(image, 150, 50).Should().Equal(255, 0, 0, 255);
    }

    [Fact]
    public void A_file_that_is_not_well_formed_is_a_decode_error()
    {
        var decode = () => SvgDecoder.Decode(Encoding.UTF8.GetBytes("""<svg xmlns="http://www.w3.org/2000/svg"><rect>"""));
        decode.Should().Throw<ImageDecodeException>();
    }

    [Fact]
    public void A_root_outside_the_svg_namespace_is_a_decode_error()
    {
        var decode = () => SvgDecoder.Decode(Encoding.UTF8.GetBytes("""<svg width="10" height="10"/>"""));
        decode.Should().Throw<ImageDecodeException>();
    }

    [Fact]
    public void An_external_entity_is_never_read()
    {
        var secret = Path.Combine(Path.GetTempPath(), $"svg-entity-{Guid.NewGuid():N}.xml");
        File.WriteAllText(secret, """<rect width="20" height="10" fill="red"/>""");
        try
        {
            var file = Encoding.UTF8.GetBytes($"""
                <!DOCTYPE svg [ <!ENTITY outside SYSTEM "{new Uri(secret).AbsoluteUri}"> ]>
                <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 20 10">&outside;</svg>
                """);

            PixelBuffer? image = null;
            try
            {
                image = SvgDecoder.Decode(file);
            }
            catch (ImageDecodeException)
            {
                // Refusing the file reads nothing either.
            }

            using (image)
                image?.Pixels.ToArray().Should().OnlyContain(b => b == 0);
        }
        finally
        {
            File.Delete(secret);
        }
    }

    [Fact]
    public void Entities_that_grow_past_their_bound_are_a_decode_error()
    {
        // Three copies of a million characters: past this decoder's bound, within the ten million XmlReader allows by default,
        // so it is this decoder's bound that refuses it.
        var entities = new StringBuilder("""<!ENTITY e0 "aaaaaaaaaa">""");
        for (var i = 1; i < 6; i++)
            entities.Append($"""<!ENTITY e{i} "&e{i - 1};&e{i - 1};&e{i - 1};&e{i - 1};&e{i - 1};&e{i - 1};&e{i - 1};&e{i - 1};&e{i - 1};&e{i - 1};">""");
        var file = Encoding.UTF8.GetBytes($"""<!DOCTYPE svg [ {entities} ]><svg xmlns="http://www.w3.org/2000/svg"><desc>&e5;&e5;&e5;</desc></svg>""");

        var decode = () => SvgDecoder.Decode(file);

        decode.Should().Throw<ImageDecodeException>();
    }

    [Fact]
    public void A_drawing_whose_uses_multiply_past_the_bound_is_a_decode_error()
    {
        // Six levels of a group that uses the one below it ten times: 10^6 shapes, ten times the bound. Few enough that a
        // renderer without the bound draws them all in seconds and the test fails, rather than drawing until the count
        // itself overflows; ten levels did that, and passed after an hour.
        var body = new StringBuilder("""<defs><rect id="l0" width="1" height="1"/>""");
        for (var level = 1; level <= 6; level++)
        {
            body.Append($"""<g id="l{level}">""");
            for (var i = 0; i < 10; i++)
                body.Append($"""<use href="#l{level - 1}"/>""");
            body.Append("</g>");
        }

        body.Append("""</defs><use href="#l6"/>""");

        var decode = () => SvgDecoder.Decode(Svg(body.ToString()));

        decode.Should().Throw<ImageDecodeException>().Which.Message.Should().Contain("elements");
    }

    // Each layer is the size of the image: 1100 of them at 1000 x 1000 are past the bound, which a thousand are not, and a
    // renderer without the bound draws them in seconds, so the test fails rather than hangs.
    [Theory]
    [InlineData("""<g opacity="0.5"><rect width="1" height="1"/></g>""")]
    [InlineData("""<rect width="1" height="1" clip-path="url(#c)"/>""")]
    [InlineData("""<rect width="1" height="1" mask="url(#m)"/>""")]
    public void A_drawing_whose_layers_cover_past_the_bound_is_a_decode_error(string element)
    {
        var body = """<defs><clipPath id="c"><rect width="1" height="1"/></clipPath><mask id="m"><rect width="1" height="1" fill="white"/></mask></defs>"""
                   + string.Concat(Enumerable.Repeat(element, 1100));

        var decode = () => SvgDecoder.Decode(Svg(body), 1000, 1000);

        decode.Should().Throw<ImageDecodeException>().Which.Message.Should().Contain("layers");
    }

    [Fact]
    public void A_use_that_draws_itself_draws_nothing()
    {
        var file = Svg("""<g id="loop"><use href="#loop"/><rect width="20" height="10" fill="#00ff00"/></g>""");

        using var image = SvgDecoder.Decode(file);

        Pixel(image, 10, 5).Should().Equal(0, 255, 0, 255);
    }

    private static byte[] Pixel(PixelBuffer image, int x, int y) => image.Row(y).Slice(x * 4, 4).ToArray();
}
