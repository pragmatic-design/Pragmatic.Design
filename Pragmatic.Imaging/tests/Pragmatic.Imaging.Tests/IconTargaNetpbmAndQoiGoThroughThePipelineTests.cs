using System.Runtime.InteropServices;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Testing.Assertions;
using SkiaSharp;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     ICO, TGA, PNM and QOI through the public API: written by <see cref="ImagePipeline.Encode" />, recognised from their
///     bytes by <see cref="ImageInfo.FromBytes" />, loaded back with the pixels they were written with, and named by
///     <see cref="ImageFormats" />. An icon is also read by Skia, a reader this module does not share code with.
/// </summary>
public class IconTargaNetpbmAndQoiGoThroughThePipelineTests
{
    private const int Width = 37;
    private const int Height = 23;

    [Theory]
    [InlineData(ImageFormat.Ico)]
    [InlineData(ImageFormat.Tga)]
    [InlineData(ImageFormat.Pnm)]
    [InlineData(ImageFormat.Qoi)]
    public void An_image_written_in_the_format_is_recognised_and_loads_back_unchanged(ImageFormat format)
    {
        // A netpbm file has no alpha: its image is opaque.
        var source = Source(alpha: format != ImageFormat.Pnm);
        using var pipeline = ImagePipeline.Load(Png(source));

        var encoded = pipeline.Encode(format);

        var info = ImageInfo.FromBytes(encoded);
        info.Format.Should().Be(format);
        info.Width.Should().Be(Width);
        info.Height.Should().Be(Height);
        using var back = ImagePipeline.Load(encoded);
        using var pixels = PngDecoder.Decode(back.Encode(ImageFormat.Png));
        pixels.Pixels.ToArray().Should().Equal(source);
    }

    [Fact]
    public void An_icon_written_here_reads_the_same_in_skia()
    {
        var source = Source(alpha: true);
        using var pipeline = ImagePipeline.Load(Png(source));

        var icon = pipeline.Encode(ImageFormat.Ico);

        using var codec = SKCodec.Create(SKData.CreateCopy(icon)) ?? throw new InvalidOperationException("Skia cannot read the icon.");
        var info = new SKImageInfo(Width, Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var bitmap = new SKBitmap(info);
        codec.GetPixels(info, bitmap.GetPixels()).Should().Be(SKCodecResult.Success);
        var read = new byte[Width * Height * 4];
        Marshal.Copy(bitmap.GetPixels(), read, 0, read.Length);
        for (var i = 0; i < read.Length; i += 4)
        {
            read[i + 3].Should().Be(source[i + 3], $"the alpha of pixel {i / 4}");
            // A pixel with no alpha has no colour to compare.
            if (source[i + 3] != 0)
                read.AsSpan(i, 3).ToArray().Should().Equal(source.AsSpan(i, 3).ToArray(), $"the colour of pixel {i / 4}");
        }
    }

    [Fact]
    public void An_image_larger_than_an_icon_holds_is_an_encode_error()
    {
        using var image = new PixelBuffer(257, 4);
        using var output = new MemoryStream();
        Codecs.Png.PngEncoder.Write(image, output);
        using var pipeline = ImagePipeline.Load(output.ToArray());

        var encode = () => pipeline.Encode(ImageFormat.Ico);

        encode.Should().Throw<ImagingException>().Which.Reason.Should().Be(ImagingError.EncodeFailed);
    }

    [Theory]
    [InlineData(".ico", ImageFormat.Ico)]
    [InlineData("CUR", ImageFormat.Ico)]
    [InlineData(".tga", ImageFormat.Tga)]
    [InlineData(".pbm", ImageFormat.Pnm)]
    [InlineData(".PGM", ImageFormat.Pnm)]
    [InlineData("ppm", ImageFormat.Pnm)]
    [InlineData(".pnm", ImageFormat.Pnm)]
    [InlineData(".qoi", ImageFormat.Qoi)]
    public void The_extension_names_the_format(string extension, ImageFormat format)
    {
        ImageFormats.FromExtension(extension).Should().Be(format);
        ImageFormats.IsKnownExtension(extension).Should().BeTrue();
        ImageFormats.FromExtension(ImageFormats.ToExtension(format)).Should().Be(format);
    }

    // A gradient with a varied alpha, transparent along the first column, so every byte of a pixel matters.
    private static byte[] Source(bool alpha)
    {
        var pixels = new byte[Width * Height * 4];
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                var o = (y * Width + x) * 4;
                pixels[o] = (byte)(x * 7);
                pixels[o + 1] = (byte)(y * 11);
                pixels[o + 2] = (byte)(x * y);
                pixels[o + 3] = !alpha ? (byte)255 : x == 0 ? (byte)0 : (byte)(40 + (x + y) * 4);
            }
        }

        return pixels;
    }

    private static byte[] Png(byte[] rgba)
    {
        using var image = new PixelBuffer(Width, Height);
        rgba.CopyTo(image.Pixels);
        using var output = new MemoryStream();
        PngEncoder.Write(image, output);
        return output.ToArray();
    }
}
