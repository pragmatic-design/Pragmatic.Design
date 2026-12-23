using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Avif;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     AVIF through <see cref="ImagePipeline" />: written by the managed encoder and read back by the managed decoder, alpha
///     included. Each assertion is on something the native library does otherwise, so none can pass on its path: it
///     wrote AVIF at one quality whatever it was asked for, and could not read AVIF at all.
/// </summary>
public class FormatRoundtripAvifTests
{
    [Fact]
    public void Encode_Avif_ProducesNonEmptyOutput()
    {
        var original = TestHelper.CreateTestPng(32, 32);

        using var pipeline = ImagePipeline.Load(original);
        var encoded = pipeline.Encode(ImageFormat.Avif);

        encoded.Should().NotBeEmpty("encoding to AVIF should produce output");
    }

    [Fact]
    public void Encode_Avif_HonoursTheQuality()
    {
        using var source = Translucent(96, 64);
        var png = PngEncoder.Encode(source);

        using var pipeline = ImagePipeline.Load(png);
        var low = pipeline.Encode(ImageFormat.Avif, quality: 30);
        var high = pipeline.Encode(ImageFormat.Avif, quality: 90);

        low.Should().Equal(AvifEncoder.Encode(source, 30));
        high.Should().Equal(AvifEncoder.Encode(source, 90));
        high.Length.Should().BeGreaterThan(low.Length, "a higher quality keeps more of the image");
    }

    [Fact]
    public void Load_Avif_RoundTripsThroughTheManagedCodec()
    {
        using var source = Translucent(96, 64);
        using var encoder = ImagePipeline.Load(PngEncoder.Encode(source));
        var avif = encoder.Encode(ImageFormat.Avif, quality: 90);

        using var pipeline = ImagePipeline.Load(avif);
        using var loaded = PngDecoder.Decode(pipeline.Encode(ImageFormat.Png));
        using var managed = AvifDecoder.Decode(avif);

        loaded.Pixels.ToArray().Should().Equal(managed.Pixels.ToArray());
        LargestDifference(loaded, source, channel: 3).Should().BeLessThan(8, "the alpha is written and read back");
        LargestDifference(loaded, source, channel: 1).Should().BeLessThan(24, "the colour survives the lossy round trip");
    }

    [Fact]
    public void Load_TruncatedAvif_IsRefusedWithTheManagedDecodersReason()
    {
        using var source = Translucent(64, 64);
        var avif = AvifEncoder.Encode(source, 80);
        var truncated = avif.AsSpan(0, avif.Length - 40).ToArray();

        var load = () => ImagePipeline.Load(truncated);

        var error = load.Should().Throw<ImagingException>().Which;
        error.Reason.Should().Be(ImagingError.DecodeFailed);
        error.Message.Should().StartWith("AVIF: ");
    }

    [Fact]
    public void Encode_Avif_AboveAHundred_IsRefused()
    {
        using var pipeline = ImagePipeline.Load(TestHelper.CreateTestPng(8, 8));

        var encode = () => pipeline.Encode(ImageFormat.Avif, quality: 101);

        encode.Should().Throw<ArgumentOutOfRangeException>();
    }

    // A gradient in each colour channel and in alpha, transparent at the left edge and opaque at the right.
    private static PixelBuffer Translucent(int width, int height)
    {
        var image = new PixelBuffer(width, height);
        for (var y = 0; y < height; y++)
        {
            var row = image.Row(y);
            for (var x = 0; x < width; x++)
            {
                row[x * 4] = (byte)(40 + (x * 160 / width));
                row[(x * 4) + 1] = (byte)(30 + (y * 180 / height));
                row[(x * 4) + 2] = 120;
                row[(x * 4) + 3] = (byte)(x * 255 / (width - 1));
            }
        }

        return image;
    }

    private static int LargestDifference(PixelBuffer a, PixelBuffer b, int channel)
    {
        var largest = 0;
        for (var y = 0; y < a.Height; y++)
        {
            var rowA = a.Row(y);
            var rowB = b.Row(y);
            for (var x = 0; x < a.Width; x++)
                largest = Math.Max(largest, Math.Abs(rowA[(x * 4) + channel] - rowB[(x * 4) + channel]));
        }

        return largest;
    }
}
