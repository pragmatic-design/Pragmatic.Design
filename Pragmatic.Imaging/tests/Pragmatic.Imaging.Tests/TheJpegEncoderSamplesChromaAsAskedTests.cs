using System.Runtime.InteropServices;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Jpeg;
using Pragmatic.Testing.Assertions;
using Pragmatic.Testing.Visual;
using SkiaSharp;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     The managed JPEG encoder writes the chroma sampling it is asked for (#1018), declared in the frame header where every decoder
///     reads it, and an independent decoder (SkiaSharp, libjpeg-turbo) reads the file back to the source's colours.
/// </summary>
public sealed class TheJpegEncoderSamplesChromaAsAskedTests
{
    private static readonly string Photograph = Path.Combine(AppContext.BaseDirectory, "References", "Photographs", "rocket.png");

    [Theory]
    [InlineData(ChromaSubsampling.Full, 50, 0x11)]
    [InlineData(ChromaSubsampling.Full, 95, 0x11)]
    [InlineData(ChromaSubsampling.Half, 50, 0x22)]
    [InlineData(ChromaSubsampling.Half, 95, 0x22)]
    [InlineData(ChromaSubsampling.Auto, 84, 0x22)]
    [InlineData(ChromaSubsampling.Auto, 85, 0x11)]
    public void TheFrameHeader_DeclaresTheSamplingAskedFor(ChromaSubsampling chroma, int quality, byte lumaSampling)
    {
        var file = Encode(Source(), quality, chroma);

        LumaSampling(file).Should().Be(lumaSampling);
    }

    [Theory]
    [InlineData(ChromaSubsampling.Full)]
    [InlineData(ChromaSubsampling.Half)]
    public void SkiaSharp_ReadsTheFileBackToTheSource(ChromaSubsampling chroma)
    {
        var source = Source();

        var decoded = Decode(Encode(source, 95, chroma));

        (decoded.Width, decoded.Height).Should().Be((source.Width, source.Height));
        Ssim.Luma(decoded, source).Should().BeGreaterThan(0.99);
    }

    [Fact]
    public void FullChroma_KeepsColourEdgesCloserToTheSourceThanHalf()
    {
        // At the same setting, the rocket's orange lights on the blue sky: 4:2:0 averages each light with the sky around it.
        var source = Source();

        var full = DeltaE2000.Images(Decode(Encode(source, 95, ChromaSubsampling.Full)), source).Mean;
        var half = DeltaE2000.Images(Decode(Encode(source, 95, ChromaSubsampling.Half)), source).Mean;

        full.Should().BeLessThan(half * 0.8, $"mean CIEDE2000 {full:0.00} at 4:4:4 against {half:0.00} at 4:2:0");
    }

    [Fact]
    public void AnUndefinedSampling_IsRefused()
    {
        using var image = new PixelBuffer(8, 8);

        var thrown = Assert.Throws<ArgumentOutOfRangeException>(() => JpegEncoder.Write(image, Stream.Null, chroma: (ChromaSubsampling)3));

        thrown.ParamName.Should().Be("chroma");
    }

    private static RgbaImage Source() => Decode(File.ReadAllBytes(Photograph));

    private static byte[] Encode(RgbaImage source, int quality, ChromaSubsampling chroma)
    {
        using var buffer = new PixelBuffer(source.Width, source.Height);
        source.Pixels.CopyTo(buffer.Pixels);
        using var output = new MemoryStream();
        JpegEncoder.Write(buffer, output, quality, chroma: chroma);
        return output.ToArray();
    }

    // The sampling factors of the first component in SOF0: marker, length, precision, height, width, count, then its id and factors.
    private static byte LumaSampling(byte[] file)
    {
        for (var i = 2; i + 11 < file.Length; i++)
        {
            if (file[i] == 0xFF && file[i + 1] == 0xC0)
                return file[i + 11];
        }

        throw new InvalidOperationException("No SOF0 in the file.");
    }

    /// <summary>SkiaSharp's decoder, to unpremultiplied RGBA: independent of the encoder.</summary>
    private static RgbaImage Decode(byte[] encoded)
    {
        using var data = SKData.CreateCopy(encoded);
        using var codec = SKCodec.Create(data) ?? throw new InvalidOperationException("Skia cannot read the bytes.");
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var bitmap = new SKBitmap(info);
        var result = codec.GetPixels(info, bitmap.GetPixels());
        if (result != SKCodecResult.Success)
            throw new InvalidOperationException($"Skia decode: {result}.");

        var pixels = new byte[info.BytesSize];
        Marshal.Copy(bitmap.GetPixels(), pixels, 0, pixels.Length);
        return new RgbaImage(info.Width, info.Height, pixels);
    }
}
