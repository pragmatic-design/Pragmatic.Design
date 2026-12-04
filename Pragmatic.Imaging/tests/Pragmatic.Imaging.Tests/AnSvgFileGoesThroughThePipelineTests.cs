using System.Text;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     SVG through the public API: recognised from its bytes, loaded at the size it asks for or drawn at another with
///     <see cref="ImagePipeline.LoadSvg" />, held to the same limits as any other file, and refused as a format to write.
/// </summary>
public class AnSvgFileGoesThroughThePipelineTests
{
    // A red square on the left half of a 40 x 20 drawing, a blue one on the right.
    private static readonly byte[] File = Encoding.UTF8.GetBytes("""
        <?xml version="1.0" encoding="UTF-8"?>
        <svg xmlns="http://www.w3.org/2000/svg" width="40" height="20">
          <rect width="20" height="20" fill="red"/>
          <rect x="20" width="20" height="20" fill="blue"/>
        </svg>
        """);

    [Fact]
    public void An_svg_file_is_recognised_with_the_size_it_asks_for()
    {
        var info = ImageInfo.FromBytes(File);

        info.Format.Should().Be(ImageFormat.Svg);
        info.Width.Should().Be(40u);
        info.Height.Should().Be(20u);
    }

    [Fact]
    public void Loaded_it_is_drawn_at_that_size()
    {
        using var pipeline = ImagePipeline.Load(File);

        pipeline.Width.Should().Be(40u);
        pipeline.Height.Should().Be(20u);
        using var image = PngDecoder.Decode(pipeline.Encode(ImageFormat.Png));
        Pixel(image, 5, 10).Should().Equal(255, 0, 0, 255);
        Pixel(image, 35, 10).Should().Equal(0, 0, 255, 255);
    }

    [Fact]
    public void Drawn_at_another_size_it_fills_that_size()
    {
        using var pipeline = ImagePipeline.LoadSvg(File, 400, 100);

        pipeline.Width.Should().Be(400u);
        pipeline.Height.Should().Be(100u);
        using var image = PngDecoder.Decode(pipeline.Encode(ImageFormat.Png));
        Pixel(image, 190, 50).Should().Equal(255, 0, 0, 255);
        Pixel(image, 210, 50).Should().Equal(0, 0, 255, 255);
    }

    [Fact]
    public void The_size_asked_for_is_held_to_the_limits()
    {
        var load = () => ImagePipeline.LoadSvg(File, 20_000, 20_000, new ImagingOptions { MaxMegapixels = 1 });

        load.Should().Throw<ImagingException>().Which.Reason.Should().Be(ImagingError.MaxMegapixelsExceeded);
    }

    [Fact]
    public void An_allow_list_without_svg_refuses_it()
    {
        var options = new ImagingOptions { AllowedFormats = [ImageFormat.Png, ImageFormat.Jpeg] };

        var load = () => ImagePipeline.Load(File, options);
        var draw = () => ImagePipeline.LoadSvg(File, 10, 10, options);

        load.Should().Throw<ImagingException>().Which.Reason.Should().Be(ImagingError.FormatNotAllowed);
        draw.Should().Throw<ImagingException>().Which.Reason.Should().Be(ImagingError.FormatNotAllowed);
    }

    [Fact]
    public void Bytes_that_are_not_svg_are_not_drawn_as_svg()
    {
        using var pipeline = ImagePipeline.Load(File);
        var png = pipeline.Encode(ImageFormat.Png);

        var draw = () => ImagePipeline.LoadSvg(png, 10, 10);

        draw.Should().Throw<ImagingException>().Which.Reason.Should().Be(ImagingError.UnsupportedFormat);
    }

    [Fact]
    public void A_file_that_is_not_well_formed_is_a_decode_error()
    {
        var broken = Encoding.UTF8.GetBytes("""<svg xmlns="http://www.w3.org/2000/svg" width="4" height="4"><rect></svg>""");

        var load = () => ImagePipeline.Load(broken);

        load.Should().Throw<ImagingException>().Which.Reason.Should().Be(ImagingError.DecodeFailed);
    }

    [Fact]
    public void Svg_is_not_a_format_to_write()
    {
        using var pipeline = ImagePipeline.Load(File);

        var encode = () => pipeline.Encode(ImageFormat.Svg);

        encode.Should().Throw<ImagingException>().Which.Reason.Should().Be(ImagingError.UnsupportedFormat);
    }

    [Theory]
    [InlineData(".svg")]
    [InlineData("SVG")]
    public void The_extension_names_the_format(string extension)
    {
        ImageFormats.FromExtension(extension).Should().Be(ImageFormat.Svg);
        ImageFormats.ToExtension(ImageFormat.Svg).Should().Be(".svg");
    }

    private static byte[] Pixel(Codecs.PixelBuffer image, int x, int y) => image.Row(y).Slice(x * 4, 4).ToArray();
}
