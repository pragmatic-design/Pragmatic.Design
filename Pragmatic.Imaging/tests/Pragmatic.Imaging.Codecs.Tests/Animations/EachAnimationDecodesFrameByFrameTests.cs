using Pragmatic.Imaging.Codecs.Animations;
using Pragmatic.Imaging.Codecs.Gif;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Imaging.Codecs.Tests.Formats;
using Pragmatic.Imaging.Codecs.WebP;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Animations;

/// <summary>
///     Every animated GIF, WebP and APNG of <c>References/Animation</c> decodes to as many frames as its reference, each the
///     canvas as it is shown, with the reference's delay, and to the number of plays its file stores.
/// </summary>
public class EachAnimationDecodesFrameByFrameTests
{
    public static TheoryData<string> Files() => AnimationFiles.All();

    // An APNG's default image is not its first frame; every other file's still decoder returns the first frame.
    public static TheoryData<string> FirstFrameIsTheStillImage()
    {
        var names = new TheoryData<string>();
        foreach (var name in AnimationFiles.All())
        {
            if (!name.Contains("default-image", StringComparison.Ordinal))
                names.Add(name);
        }

        return names;
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void Every_frame_is_the_canvas_as_shown_with_its_delay(string name)
    {
        var file = FormatFiles.Read(name);
        var (frames, delays, plays) = AnimationFiles.Timing(name);

        using var animation = AnimationFiles.Decode(name, file);

        AnimationFiles.FrameCount(name, file).Should().Be(frames);
        animation.Frames.Should().HaveCount(frames);
        animation.PlayCount.Should().Be(plays);
        for (var n = 0; n < frames; n++)
        {
            animation.Frames[n].Delay.Should().Be(TimeSpan.FromMilliseconds(delays[n]));
            AnimationFiles.AssertShows(animation.Frames[n].Image.Pixels, AnimationFiles.Frame(name, n), $"{name}, frame {n}");
        }
    }

    [Theory]
    [MemberData(nameof(FirstFrameIsTheStillImage))]
    public void The_first_frame_alone_is_what_the_still_decoder_returns(string name)
    {
        var file = FormatFiles.Read(name);

        using var animation = AnimationFiles.Decode(name, file);
        using var first = Path.GetExtension(name) switch
        {
            ".gif" => GifDecoder.Decode(file),
            ".webp" => WebPDecoder.Decode(file),
            _ => PngDecoder.Decode(file),
        };

        (animation.Width, animation.Height).Should().Be((first.Width, first.Height));
        AnimationFiles.AssertShows(animation.Frames[0].Image.Pixels, first.Pixels, name);
    }

    [Theory]
    [InlineData("Animation/sprite-background.gif", new[] { FrameDisposal.Background, FrameDisposal.Background, FrameDisposal.Background, FrameDisposal.Background })]
    [InlineData("Animation/overlay-previous.gif", new[] { FrameDisposal.None, FrameDisposal.Previous, FrameDisposal.Previous, FrameDisposal.Previous })]
    [InlineData("Animation/assembled.gif", new[] { FrameDisposal.Previous, FrameDisposal.None, FrameDisposal.Background, FrameDisposal.None })]
    [InlineData("Animation/sprite-lossy.webp", new[] { FrameDisposal.Background, FrameDisposal.Background, FrameDisposal.Background, FrameDisposal.None })]
    [InlineData("Animation/blend-assembled.webp", new[] { FrameDisposal.None, FrameDisposal.Background, FrameDisposal.None })]
    [InlineData("Animation/sprite-background.apng", new[] { FrameDisposal.Background, FrameDisposal.Background, FrameDisposal.Background, FrameDisposal.Background })]
    [InlineData("Animation/overlay-previous.apng", new[] { FrameDisposal.None, FrameDisposal.Previous, FrameDisposal.Previous, FrameDisposal.Previous })]
    public void Each_frame_carries_the_disposal_its_file_names(string name, FrameDisposal[] expected)
    {
        using var animation = AnimationFiles.Decode(name, FormatFiles.Read(name));

        animation.Frames.Select(f => f.Disposal).Should().Equal(expected);
    }

    [Theory]
    [InlineData("Animation/panning-forever.gif")]
    [InlineData("Animation/panning-lossless.webp")]
    [InlineData("Animation/panning.apng")]
    public void A_still_image_is_one_frame_played_once(string name)
    {
        // The first frame, written alone as a still image of the same format by this module's own still encoder.
        using var source = AnimationFiles.Decode(name, FormatFiles.Read(name));
        var first = source.Frames[0].Image;
        var still = Path.GetExtension(name) switch
        {
            ".gif" => GifEncoder.Encode(first),
            ".webp" => WebPEncoder.EncodeLossless(first),
            _ => Png(first),
        };

        using var animation = AnimationFiles.Decode(name, still);

        animation.Frames.Should().HaveCount(1);
        animation.PlayCount.Should().Be(1);
        AnimationFiles.FrameCount(name, still).Should().Be(1);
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
            var thrown = Thrown(name, cut, out var decoded);
            // PNG inflates through ZLibStream, which reports corrupt deflate data as InvalidDataException, as PngDecoder does.
            if (thrown is ImageDecodeException || thrown is InvalidDataException && name.EndsWith(".apng", StringComparison.Ordinal))
                continue;
            if (thrown is not null)
                Assert.Fail($"{name} cut to {length} of {file.Length} bytes threw {thrown.GetType().Name}: {thrown.Message}");
            // A file cut right after a frame holds the frames before it.
            decoded.Should().BeLessThan(frames);
            AnimationFiles.FrameCount(name, cut.Span).Should().Be(decoded);
        }
    }

    private static byte[] Png(PixelBuffer image)
    {
        using var output = new MemoryStream();
        PngEncoder.Write(image, output);
        return output.ToArray();
    }

    private static Exception? Thrown(string name, ReadOnlyMemory<byte> data, out int frames)
    {
        frames = 0;
        try
        {
            using var animation = AnimationFiles.Decode(name, data.ToArray());
            frames = animation.Frames.Count;
            return null;
        }
        catch (Exception e)
        {
            return e;
        }
    }
}
