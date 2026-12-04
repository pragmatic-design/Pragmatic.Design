using Pragmatic.Imaging.Codecs.Animations;
using Pragmatic.Imaging.Codecs.Gif;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Imaging.Codecs.Tests.Formats;
using Pragmatic.Imaging.Codecs.WebP;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Animations;

/// <summary>
///     An animation written in its own format reads back as the same frames, delays and play count: a WebP is written
///     lossless, an APNG exactly, and every frame of the GIF references has at most 256 colours, so its palette loses
///     nothing.
/// </summary>
public class AnAnimationEncodesWhatItDecodesTests
{
    public static TheoryData<string> Files() => AnimationFiles.All();

    [Theory]
    [MemberData(nameof(Files))]
    public void A_reference_animation_reads_back_as_itself(string name)
    {
        using var original = AnimationFiles.Decode(name, FormatFiles.Read(name));

        var written = Path.GetExtension(name) switch
        {
            ".gif" => GifEncoder.EncodeAnimation(original),
            ".webp" => WebPEncoder.EncodeAnimation(original),
            _ => PngEncoder.EncodeAnimation(original),
        };
        using var read = AnimationFiles.Decode(name, written);

        read.PlayCount.Should().Be(original.PlayCount);
        read.Frames.Select(f => f.Delay).Should().Equal(original.Frames.Select(f => f.Delay));
        AnimationFiles.AssertSame(read, original, name);
    }

    [Fact]
    public void Writing_to_a_stream_writes_the_same_bytes()
    {
        using var animation = GifDecoder.DecodeAnimation(FormatFiles.Read("Animation/sprite-background.gif"));
        using var stream = new MemoryStream();

        GifEncoder.WriteAnimation(animation, stream);

        stream.ToArray().Should().Equal(GifEncoder.EncodeAnimation(animation));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(14, 1)]
    [InlineData(15, 2)]
    [InlineData(1234, 123)]
    [InlineData(700_000, 65_535)]
    public void A_delay_is_written_in_hundredths_of_a_second_rounded(int milliseconds, int hundredths)
    {
        using var animation = new Animation([new AnimationFrame(Opaque(), TimeSpan.FromMilliseconds(milliseconds))], playCount: 1);

        using var read = GifDecoder.DecodeAnimation(GifEncoder.EncodeAnimation(animation));

        read.Frames[0].Delay.Should().Be(TimeSpan.FromMilliseconds(hundredths * 10));
    }

    [Theory]
    [InlineData(Animation.Forever)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(65_536)]
    public void The_play_count_is_written_as_it_is_held(int plays)
    {
        using var animation = new Animation([new AnimationFrame(Opaque(), TimeSpan.Zero)], plays);

        using var read = GifDecoder.DecodeAnimation(GifEncoder.EncodeAnimation(animation));

        read.PlayCount.Should().Be(plays);
    }

    [Theory]
    [InlineData(1, false, 0)]
    [InlineData(Animation.Forever, true, 0)]
    [InlineData(2, true, 1)]
    public void A_gif_stores_the_repeats_after_the_first_play(int plays, bool extension, int repeats)
    {
        using var animation = new Animation([new AnimationFrame(Opaque(), TimeSpan.Zero)], plays);

        var file = GifEncoder.EncodeAnimation(animation);

        var at = file.AsSpan().IndexOf("NETSCAPE2.0"u8);
        (at >= 0).Should().Be(extension);
        if (extension)
            BitConverter.ToUInt16(file, at + 13).Should().Be((ushort)repeats);
    }

    [Fact]
    public void A_play_count_a_gif_cannot_hold_is_refused()
    {
        using var animation = new Animation([new AnimationFrame(Opaque(), TimeSpan.Zero)], 65_537);

        var encode = () => GifEncoder.EncodeAnimation(animation);

        encode.Should().Throw<ArgumentException>().WithMessage("*65536*");
    }

    [Fact]
    public void Frames_of_different_sizes_are_not_an_animation()
    {
        var frames = new[] { new AnimationFrame(Opaque(), TimeSpan.Zero), new AnimationFrame(new PixelBuffer(3, 2), TimeSpan.Zero) };

        var create = () => new Animation(frames, 1);

        create.Should().Throw<ArgumentException>().WithMessage("*size of the first*");
    }

    private static PixelBuffer Opaque()
    {
        var image = new PixelBuffer(2, 2);
        image.Pixels.Fill(255);
        return image;
    }
}
