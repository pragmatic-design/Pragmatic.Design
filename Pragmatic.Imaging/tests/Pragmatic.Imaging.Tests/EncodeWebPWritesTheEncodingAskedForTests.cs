using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     <see cref="ImagePipeline.EncodeWebP" /> writes what it is asked for: lossy is the managed lossy encoder's file at the quality
///     given, and what <see cref="ImageFormat.WebP" /> writes at that quality; lossless is the lossless encoder's file, which only a
///     call that names it gets. To a stream as to an array.
/// </summary>
public sealed class EncodeWebPWritesTheEncodingAskedForTests
{
    [Fact]
    public void EncodeWebP_Lossy_IsWhatEncodeOfWebPWritesAtTheSameQuality()
    {
        using var pipeline = ImagePipeline.Load(Png());

        pipeline.EncodeWebP(WebPEncoding.Lossy, quality: 75).Should().Equal(pipeline.Encode(ImageFormat.WebP, quality: 75));
    }

    [Fact]
    public void EncodeWebP_Lossless_IsTheManagedLosslessEncodersFile()
    {
        using var source = Exif.OrientedImages.Pixels();
        var reference = Codecs.WebP.WebPEncoder.EncodeLossless(source);
        using var pipeline = ImagePipeline.Load(Png());

        var encoded = pipeline.EncodeWebP(WebPEncoding.Lossless);

        encoded.Should().Equal(reference);
        System.Text.Encoding.ASCII.GetString(encoded, 12, 4).Should().Be("VP8L");
    }

    [Fact]
    public void EncodeWebP_Lossy_IsTheManagedLossyEncodersFileAtThatQuality()
    {
        using var source = Exif.OrientedImages.Pixels();
        var reference = Codecs.WebP.WebPEncoder.EncodeLossy(source, 60);
        using var pipeline = ImagePipeline.Load(Png());

        var encoded = pipeline.EncodeWebP(WebPEncoding.Lossy, quality: 60);

        encoded.Should().Equal(reference);
        System.Text.Encoding.ASCII.GetString(encoded, 12, 4).Should().Be("VP8 ");
    }

    [Fact]
    public void EncodeWebPTo_Lossy_WritesTheSameFileToTheStream()
    {
        using var pipeline = ImagePipeline.Load(Png());
        using var output = new MemoryStream();

        pipeline.EncodeWebPTo(output, WebPEncoding.Lossy, quality: 60);

        output.ToArray().Should().Equal(pipeline.EncodeWebP(WebPEncoding.Lossy, quality: 60));
    }

    [Fact]
    public void EncodeWebP_AboveQuality100_Throws()
    {
        using var pipeline = ImagePipeline.Load(Png());

        var encode = () => pipeline.EncodeWebP(WebPEncoding.Lossy, quality: 101);

        encode.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void EncodeWebP_OfAnEncodingThatIsNotOne_Throws()
    {
        using var pipeline = ImagePipeline.Load(Png());

        var encode = () => pipeline.EncodeWebP((WebPEncoding)7);

        encode.Should().Throw<ArgumentOutOfRangeException>();
    }

    private static byte[] Png()
    {
        using var source = Exif.OrientedImages.Pixels();
        using var png = new MemoryStream();
        Codecs.Png.PngEncoder.Write(source, png);
        return png.ToArray();
    }
}
