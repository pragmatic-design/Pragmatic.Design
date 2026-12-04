using System.Buffers.Binary;
using Pragmatic.Imaging.Codecs.Animations;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Imaging.Codecs.WebP;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Animations;

/// <summary>
///     What a written animated WebP or APNG says about itself that reading it back with this module's decoders cannot show:
///     the APNG sequence numbers a strict reader checks, the WebP alpha flag, the play counts each format can hold, and a
///     first APNG frame disposed to the previous canvas, which the format treats as disposed to the background.
/// </summary>
public class AWrittenWebPOrApngFollowsItsFormatTests
{
    [Fact]
    public void The_apng_frame_controls_and_data_are_numbered_from_zero_without_a_gap()
    {
        using var animation = new Animation([Frame(255), Frame(200), Frame(120)], Animation.Forever);

        var file = PngEncoder.EncodeAnimation(animation);

        var sequence = new List<int>();
        foreach (var (type, data) in Chunks(file))
        {
            if (type is PngChunk.Fctl or PngChunk.Fdat)
                sequence.Add(BinaryPrimitives.ReadInt32BigEndian(data));
        }

        sequence.Should().Equal(Enumerable.Range(0, sequence.Count));
        sequence.Count.Should().Be(5);
    }

    [Theory]
    [InlineData(255, false)]
    [InlineData(200, true)]
    public void A_webp_animation_says_it_has_alpha_when_a_frame_is_not_opaque(byte alpha, bool flagged)
    {
        using var animation = new Animation([Frame(255), Frame(alpha)], 1);

        var file = WebPEncoder.EncodeAnimation(animation);

        file.AsSpan(12, 4).SequenceEqual("VP8X"u8).Should().BeTrue();
        (file[20] & 0x02).Should().Be(0x02);
        ((file[20] & 0x10) != 0).Should().Be(flagged);
    }

    [Theory]
    [InlineData(Animation.Forever)]
    [InlineData(1)]
    [InlineData(65_535)]
    public void A_webp_or_apng_keeps_its_play_count(int plays)
    {
        using var animation = new Animation([Frame(255)], plays);

        using var webp = WebPDecoder.DecodeAnimation(WebPEncoder.EncodeAnimation(animation));
        using var apng = PngDecoder.DecodeAnimation(PngEncoder.EncodeAnimation(animation));

        webp.PlayCount.Should().Be(plays);
        apng.PlayCount.Should().Be(plays);
    }

    [Fact]
    public void A_play_count_a_webp_cannot_hold_is_refused()
    {
        using var animation = new Animation([Frame(255)], 65_536);

        var encode = () => WebPEncoder.EncodeAnimation(animation);

        encode.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void A_first_apng_frame_disposed_to_the_previous_canvas_is_disposed_to_the_background()
    {
        using var animation = new Animation([Frame(255), Frame(255)], 1);
        var file = PngEncoder.EncodeAnimation(animation);
        // The first frame control's dispose byte, 24 bytes into its data, rewritten to PREVIOUS with its CRC.
        var at = file.AsSpan().IndexOf("fcTL"u8);
        file[at + 4 + 24] = ApngFrameControl.DisposePrevious;
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(at + 4 + 26),
            Crc32.Finish(Crc32.Append(Crc32.Initial, file.AsSpan(at, 4 + 26))));

        using var read = PngDecoder.DecodeAnimation(file);

        read.Frames[0].Disposal.Should().Be(FrameDisposal.Background);
    }

    private static AnimationFrame Frame(byte alpha)
    {
        var image = new PixelBuffer(3, 2);
        for (var i = 0; i < image.Pixels.Length; i += 4)
        {
            image.Pixels[i] = (byte)(i * 20);
            image.Pixels[i + 1] = alpha;
            image.Pixels[i + 2] = 90;
            image.Pixels[i + 3] = alpha;
        }

        return new AnimationFrame(image, TimeSpan.FromMilliseconds(40));
    }

    private static IEnumerable<(uint Type, byte[] Data)> Chunks(byte[] file)
    {
        for (var at = 8; at < file.Length;)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(at));
            yield return (BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(at + 4)), file.AsSpan(at + 8, length).ToArray());
            at += 12 + length;
        }
    }
}
