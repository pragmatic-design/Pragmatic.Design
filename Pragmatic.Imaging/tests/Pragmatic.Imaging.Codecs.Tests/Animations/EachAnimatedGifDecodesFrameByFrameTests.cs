using Pragmatic.Imaging.Codecs.Animations;
using Pragmatic.Imaging.Codecs.Gif;
using Pragmatic.Imaging.Codecs.Tests.Formats;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Animations;

/// <summary>
///     Every animated GIF of <c>References/Animation</c> decodes to as many frames as its reference, each the canvas as it is
///     shown, with the reference's delay, and to the loop count it stores.
/// </summary>
public class EachAnimatedGifDecodesFrameByFrameTests
{
    public static TheoryData<string> Files() => AnimationFiles.All();

    [Theory]
    [MemberData(nameof(Files))]
    public void Every_frame_is_the_canvas_as_shown_with_its_delay(string name)
    {
        var file = FormatFiles.Read(name);
        var (frames, delays, loop) = AnimationFiles.Timing(name);

        using var animation = GifDecoder.DecodeAnimation(file);

        GifDecoder.FrameCount(file).Should().Be(frames);
        animation.Frames.Should().HaveCount(frames);
        animation.LoopCount.Should().Be(loop);
        (animation.Width, animation.Height).Should().Be(GifDecoder.Identify(file));
        for (var n = 0; n < frames; n++)
        {
            animation.Frames[n].Delay.Should().Be(TimeSpan.FromMilliseconds(delays[n]));
            AnimationFiles.AssertShows(animation.Frames[n].Image.Pixels, AnimationFiles.Frame(name, n), $"{name}, frame {n}");
        }
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void The_first_frame_alone_is_what_the_single_image_decoder_returns(string name)
    {
        var file = FormatFiles.Read(name);

        using var animation = GifDecoder.DecodeAnimation(file);
        using var first = GifDecoder.Decode(file);

        AnimationFiles.AssertShows(animation.Frames[0].Image.Pixels, first.Pixels, name);
    }

    [Theory]
    [InlineData("Animation/sprite-background.gif", new[] { FrameDisposal.Background, FrameDisposal.Background, FrameDisposal.Background, FrameDisposal.Background })]
    [InlineData("Animation/overlay-previous.gif", new[] { FrameDisposal.None, FrameDisposal.Previous, FrameDisposal.Previous, FrameDisposal.Previous })]
    [InlineData("Animation/assembled.gif", new[] { FrameDisposal.Previous, FrameDisposal.None, FrameDisposal.Background, FrameDisposal.None })]
    public void Each_frame_carries_the_disposal_its_file_names(string name, FrameDisposal[] expected)
    {
        using var animation = GifDecoder.DecodeAnimation(FormatFiles.Read(name));

        animation.Frames.Select(f => f.Disposal).Should().Equal(expected);
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void Every_truncation_decodes_fewer_frames_or_is_a_decode_error(string name)
    {
        var file = FormatFiles.Read(name);
        var frames = AnimationFiles.Timing(name).Frames;
        var step = Math.Max(1, file.Length / 97);
        for (var length = 0; length < file.Length - 1; length += step)
        {
            var cut = file.AsMemory(0, length);
            var thrown = Thrown(cut, out var decoded);
            if (thrown is ImageDecodeException)
                continue;
            if (thrown is not null)
                Assert.Fail($"{name} cut to {length} of {file.Length} bytes threw {thrown.GetType().Name}: {thrown.Message}");
            // A file that ends right after a frame's data, with no trailer, holds the frames before.
            decoded.Should().BeLessThan(frames);
            GifDecoder.FrameCount(cut.Span).Should().Be(decoded);
        }
    }

    private static Exception? Thrown(ReadOnlyMemory<byte> data, out int frames)
    {
        frames = 0;
        try
        {
            using var animation = GifDecoder.DecodeAnimation(data.Span);
            frames = animation.Frames.Count;
            return null;
        }
        catch (Exception e)
        {
            return e;
        }
    }
}
