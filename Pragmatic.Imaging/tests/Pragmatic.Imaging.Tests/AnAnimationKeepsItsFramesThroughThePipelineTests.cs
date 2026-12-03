using System.Runtime.InteropServices;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Animations;
using Pragmatic.Imaging.Codecs.Gif;
using Pragmatic.Testing.Assertions;
using SkiaSharp;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     An animated GIF through <see cref="ImageAnimation" />: resized, it keeps its frame count, delays and loop count, each
///     frame resized as a single image would be; written back, Skia, a reader this module shares no code with, reads the
///     same frames, durations and repetitions. The limits bound every frame together.
/// </summary>
public class AnAnimationKeepsItsFramesThroughThePipelineTests
{
    private static readonly string References = Path.Combine(AppContext.BaseDirectory, "References", "Animation");

    private static byte[] Read(string name) => File.ReadAllBytes(Path.Combine(References, name));

    [Theory]
    [InlineData("panning-forever.gif", 5, 0)]
    [InlineData("sprite-background.gif", 4, 3)]
    [InlineData("flat-once.gif", 3, null)]
    public void A_resized_animation_keeps_its_frames_delays_and_loop_count(string name, int frames, int? loop)
    {
        using var animation = ImageAnimation.Load(Read(name));
        var delays = animation.Delays;
        animation.FrameCount.Should().Be(frames);
        animation.LoopCount.Should().Be(loop);

        animation.Resize(30, 20);

        animation.Width.Should().Be(30u);
        animation.Height.Should().Be(20u);
        animation.FrameCount.Should().Be(frames);
        animation.Delays.Should().Equal(delays);
        animation.LoopCount.Should().Be(loop);
        using var written = ImageAnimation.Load(animation.Encode());
        written.FrameCount.Should().Be(frames);
        written.Delays.Should().Equal(delays);
        written.LoopCount.Should().Be(loop);
    }

    [Fact]
    public void Every_frame_is_resized_as_that_frame_alone_would_be()
    {
        var file = Read("overlay-previous.gif");
        using var animation = ImageAnimation.Load(file);

        animation.Resize(30, 20, ResizeFilter.Lanczos3);

        using var original = ImageAnimation.Load(file);
        for (var n = 0; n < animation.FrameCount; n++)
        {
            using var alone = original.Frame(n).Resize(30, 20, ResizeFilter.Lanczos3);
            using var frame = animation.Frame(n);
            frame.Encode(ImageFormat.Png).Should().Equal(alone.Encode(ImageFormat.Png), $"frame {n}");
        }
    }

    [Fact]
    public void Each_frame_is_the_canvas_shown_at_its_index()
    {
        var file = Read("overlay-previous.gif");
        using var animation = ImageAnimation.Load(file);
        using var decoded = GifDecoder.DecodeAnimation(file);

        for (var n = 0; n < animation.FrameCount; n++)
        {
            using var frame = animation.Frame(n);
            using var pixels = Codecs.Png.PngDecoder.Decode(frame.Encode(ImageFormat.Png));
            pixels.Pixels.ToArray().Should().Equal(decoded.Frames[n].Image.Pixels.ToArray(), $"frame {n}");
        }
    }

    [Theory]
    [InlineData("panning-forever.gif")]
    [InlineData("sprite-background.gif")]
    [InlineData("overlay-previous.gif")]
    [InlineData("flat-once.gif")]
    [InlineData("assembled.gif")]
    public void Skia_reads_the_written_animation_as_this_module_does(string name)
    {
        using var animation = ImageAnimation.Load(Read(name));
        animation.Resize(30, 20);

        var written = animation.Encode();

        using var mine = GifDecoder.DecodeAnimation(written);
        using var codec = SKCodec.Create(SKData.CreateCopy(written)) ?? throw new InvalidOperationException("Skia cannot read the animation.");
        codec.FrameCount.Should().Be(mine.Frames.Count);
        codec.FrameInfo.Select(f => f.Duration).Should().Equal(mine.Frames.Select(f => (int)f.Delay.TotalMilliseconds));
        // Skia counts repetitions after the first play, -1 for forever, 0 for a file with no loop count.
        codec.RepetitionCount.Should().Be(mine.LoopCount switch { null => 0, 0 => -1, var count => count.Value });
        var info = new SKImageInfo(30, 20, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var bitmap = new SKBitmap(info);
        for (var n = 0; n < mine.Frames.Count; n++)
        {
            codec.GetPixels(info, bitmap.GetPixels(), new SKCodecOptions(n)).Should().Be(SKCodecResult.Success);
            var read = new byte[30 * 20 * 4];
            Marshal.Copy(bitmap.GetPixels(), read, 0, read.Length);
            var expected = mine.Frames[n].Image.Pixels;
            for (var i = 0; i < read.Length; i += 4)
            {
                read[i + 3].Should().Be(expected[i + 3], $"the alpha of pixel {i / 4} of frame {n}");
                if (expected[i + 3] != 0)
                    read.AsSpan(i, 3).ToArray().Should().Equal(expected.Slice(i, 3).ToArray(), $"the colour of pixel {i / 4} of frame {n}");
            }
        }
    }

    [Fact]
    public void The_megapixel_limit_counts_every_frame()
    {
        var two = Animation(600, 600, frames: 2);
        var three = Animation(600, 600, frames: 3);
        var options = new ImagingOptions { MaxMegapixels = 1 };

        using (ImageAnimation.Load(two, options))
        {
        }

        var load = () => ImageAnimation.Load(three, options);

        load.Should().Throw<ImagingException>().Which.Reason.Should().Be(ImagingError.MaxMegapixelsExceeded);
    }

    [Fact]
    public void An_image_that_is_not_a_gif_is_not_read_as_an_animation()
    {
        using var animation = ImageAnimation.Load(Read("flat-once.gif"));
        using var first = animation.Frame(0);
        var png = first.Encode(ImageFormat.Png);

        var load = () => ImageAnimation.Load(png);

        load.Should().Throw<ImagingException>().Which.Reason.Should().Be(ImagingError.UnsupportedFormat);
    }

    [Fact]
    public void An_animation_is_written_as_gif_only()
    {
        using var animation = ImageAnimation.Load(Read("flat-once.gif"));

        var encode = () => animation.Encode(ImageFormat.Png);

        encode.Should().Throw<ImagingException>().Which.Reason.Should().Be(ImagingError.UnsupportedFormat);
    }

    [Fact]
    public void A_truncated_animation_is_a_decode_error()
    {
        var file = Read("panning-forever.gif");

        var load = () => ImageAnimation.Load(file.AsSpan(0, 200).ToArray());

        load.Should().Throw<ImagingException>().Which.Reason.Should().Be(ImagingError.DecodeFailed);
    }

    [Fact]
    public void A_frame_outlives_the_animation_it_was_taken_from()
    {
        ImagePipeline frame;
        using (var animation = ImageAnimation.Load(Read("sprite-background.gif")))
            frame = animation.Frame(1);

        using (frame)
            frame.Width.Should().Be(48u);
    }

    private static byte[] Animation(int width, int height, int frames)
    {
        var list = new List<AnimationFrame>();
        for (var n = 0; n < frames; n++)
        {
            var image = new PixelBuffer(width, height);
            image.Pixels.Fill((byte)(40 * (n + 1)));
            list.Add(new AnimationFrame(image, TimeSpan.FromMilliseconds(100)));
        }

        using var animation = new Animation(list, loopCount: 0);
        return GifEncoder.EncodeAnimation(animation);
    }
}
