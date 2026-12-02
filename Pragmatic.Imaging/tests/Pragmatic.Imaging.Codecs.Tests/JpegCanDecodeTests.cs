using Pragmatic.Imaging.Codecs.Jpeg;
using Pragmatic.Imaging.Codecs.Tests.Metadata;
using Xunit;

namespace Pragmatic.Imaging.Codecs.Tests;

/// <summary>
///     <see cref="JpegDecoder.CanDecode" /> answers from the frame header what <see cref="JpegDecoder.Decode" />
///     would refuse, so a caller can route a lossless or hierarchical JPEG elsewhere: checked by editing one
///     field of a real frame header at a time. The kinds it accepts are decoded in
///     <see cref="JpegDecoderReadsEveryKindTests" />.
/// </summary>
public class JpegCanDecodeTests
{
    [Fact]
    public void A_baseline_ycbcr_jpeg_is_decodable()
    {
        Assert.True(JpegDecoder.CanDecode(Jpegs.Plain()));
    }

    [Fact]
    public void Four_components_are_decodable()
    {
        var jpeg = Jpegs.Plain();
        jpeg[FrameHeader(jpeg) + 4 + 5] = 4;

        Assert.True(JpegDecoder.CanDecode(jpeg));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    public void Two_or_five_components_are_not(byte count)
    {
        var jpeg = Jpegs.Plain();
        jpeg[FrameHeader(jpeg) + 4 + 5] = count;

        Assert.False(JpegDecoder.CanDecode(jpeg));
    }

    // T.81 B.2.2: baseline is 8-bit; the extended and progressive processes allow 12.
    [Fact]
    public void Twelve_bit_samples_are_decodable_outside_baseline_only()
    {
        var jpeg = Jpegs.Plain();
        jpeg[FrameHeader(jpeg) + 4] = 12;
        Assert.False(JpegDecoder.CanDecode(jpeg));
        Assert.Throws<ImageDecodeException>(() => JpegDecoder.Decode(jpeg).Dispose());

        jpeg[FrameHeader(jpeg) + 1] = 0xC1;
        Assert.True(JpegDecoder.CanDecode(jpeg));
    }

    [Theory]
    [InlineData(0xC9)] // extended sequential, arithmetic-coded
    [InlineData(0xCA)] // progressive, arithmetic-coded
    public void Arithmetic_coded_frames_are_decodable(byte marker)
    {
        var jpeg = Jpegs.Plain();
        jpeg[FrameHeader(jpeg) + 1] = marker;

        Assert.True(JpegDecoder.CanDecode(jpeg));
    }

    [Theory]
    [InlineData(0xC3)] // lossless
    [InlineData(0xC5)] // hierarchical
    [InlineData(0xCB)] // lossless, arithmetic-coded
    public void Other_frame_types_are_not(byte marker)
    {
        var jpeg = Jpegs.Plain();
        jpeg[FrameHeader(jpeg) + 1] = marker;

        Assert.False(JpegDecoder.CanDecode(jpeg));
        Assert.Throws<ImageDecodeException>(() => JpegDecoder.Decode(jpeg).Dispose());
    }

    /// <summary>The offset of the SOF0 marker's 0xFF.</summary>
    private static int FrameHeader(byte[] jpeg)
    {
        for (var at = 2; at < jpeg.Length; at += Jpegs.SegmentLength(jpeg, at))
        {
            if (jpeg[at + 1] == 0xC0)
                return at;
        }

        throw new InvalidOperationException("The encoder wrote no SOF0.");
    }
}
