using Pragmatic.Imaging.Codecs.Animations;
using Pragmatic.Imaging.Codecs.Gif;
using Pragmatic.Imaging.Codecs.Tests.Formats;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Animations;

/// <summary>
///     An animation written as a GIF reads back as the same frames, delays and loop count: every frame of the references
///     has at most 256 colours, so its palette loses nothing.
/// </summary>
public class AnAnimationEncodesWhatItDecodesTests
{
    public static TheoryData<string> Files() => AnimationFiles.All();

    [Theory]
    [MemberData(nameof(Files))]
    public void A_reference_animation_reads_back_as_itself(string name)
    {
        using var original = GifDecoder.DecodeAnimation(FormatFiles.Read(name));

        var written = GifEncoder.EncodeAnimation(original);
        using var read = GifDecoder.DecodeAnimation(written);

        read.LoopCount.Should().Be(original.LoopCount);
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
        using var animation = new Animation([new AnimationFrame(Opaque(), TimeSpan.FromMilliseconds(milliseconds))], loopCount: null);

        using var read = GifDecoder.DecodeAnimation(GifEncoder.EncodeAnimation(animation));

        read.Frames[0].Delay.Should().Be(TimeSpan.FromMilliseconds(hundredths * 10));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(65_535)]
    public void The_loop_count_is_written_as_it_is_held(int? loop)
    {
        using var animation = new Animation([new AnimationFrame(Opaque(), TimeSpan.Zero)], loop);

        using var read = GifDecoder.DecodeAnimation(GifEncoder.EncodeAnimation(animation));

        read.LoopCount.Should().Be(loop);
    }

    [Fact]
    public void A_loop_count_a_gif_cannot_hold_is_refused()
    {
        using var animation = new Animation([new AnimationFrame(Opaque(), TimeSpan.Zero)], 65_536);

        var encode = () => GifEncoder.EncodeAnimation(animation);

        encode.Should().Throw<ArgumentException>().WithMessage("*65535*");
    }

    [Fact]
    public void Frames_of_different_sizes_are_not_an_animation()
    {
        var frames = new[] { new AnimationFrame(Opaque(), TimeSpan.Zero), new AnimationFrame(new PixelBuffer(3, 2), TimeSpan.Zero) };

        var create = () => new Animation(frames, null);

        create.Should().Throw<ArgumentException>().WithMessage("*size of the first*");
    }

    private static PixelBuffer Opaque()
    {
        var image = new PixelBuffer(2, 2);
        image.Pixels.Fill(255);
        return image;
    }
}
