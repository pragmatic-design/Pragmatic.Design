using Pragmatic.Imaging.Codecs.Jpeg;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     A CMYK, YCCK, 12-bit or arithmetic-coded JPEG loads through the managed decoder, not the native library (#1008). The
///     native library refuses the 12-bit and arithmetic-coded files, so on its path their load fails; it reads CMYK and YCCK, with
///     its own IDCT and conversion, so the load is held to the managed decode pixel for pixel, which its decode is not.
/// </summary>
public sealed class EveryJpegKindLoadsManagedTests
{
    private static readonly string Directory = Path.Combine(AppContext.BaseDirectory, "References", "Jpeg");

    [Theory]
    [InlineData("chelsea-cmyk.jpg")]
    [InlineData("chelsea-ycck.jpg")]
    [InlineData("chelsea-420-12bit.jpg")]
    [InlineData("chelsea-420-12bit-progressive.jpg")]
    [InlineData("chelsea-420-arithmetic.jpg")]
    [InlineData("chelsea-420-arithmetic-progressive.jpg")]
    [InlineData("chelsea-420-arithmetic-restart.jpg")]
    [InlineData("chelsea-rgb.jpg")]
    public void The_load_is_the_managed_decode(string file)
    {
        var bytes = File.ReadAllBytes(Path.Combine(Directory, file));
        using var managed = JpegDecoder.Decode(bytes);

        using var loaded = ImagePipeline.Load(bytes);
        // The pipeline shows its pixels only encoded: a PNG keeps them as they are.
        using var shown = PngDecoder.Decode(loaded.Encode(ImageFormat.Png));

        shown.Pixels.ToArray().SequenceEqual(managed.Pixels.ToArray()).Should().BeTrue($"{file} loads as the managed decoder reads it");
    }

    // A lossless (SOF3) or hierarchical (SOF5) frame: neither decoder reads it, and the refusal is the managed decoder's, which names
    // the kind, not the native library's. Made by changing the frame marker of a real file, as JpegCanDecodeTests does.
    [Theory]
    [InlineData(0xC3, "lossless")]
    [InlineData(0xC5, "hierarchical")]
    public void A_lossless_or_hierarchical_jpeg_is_refused_by_the_managed_decoder(byte marker, string kind)
    {
        var bytes = File.ReadAllBytes(Path.Combine(Directory, "chelsea-420.jpg"));
        bytes[FrameMarker(bytes)] = marker;

        var refusal = Assert.Throws<ImagingException>(() => ImagePipeline.Load(bytes).Dispose());

        refusal.Reason.Should().Be(ImagingError.DecodeFailed);
        refusal.Message.Should().Contain("lossless or hierarchical", $"a {kind} frame is refused as one");
    }

    // The byte after the 0xFF of the file's SOF0.
    private static int FrameMarker(byte[] jpeg)
    {
        for (var at = 2; at + 3 < jpeg.Length; at += 2 + ((jpeg[at + 2] << 8) | jpeg[at + 3]))
        {
            if (jpeg[at + 1] == 0xC0)
                return at + 1;
        }

        throw new InvalidOperationException("The file has no SOF0.");
    }
}
