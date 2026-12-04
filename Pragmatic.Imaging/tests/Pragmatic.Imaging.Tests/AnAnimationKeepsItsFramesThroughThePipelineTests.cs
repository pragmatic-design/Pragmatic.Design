using System.Runtime.InteropServices;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Animations;
using Pragmatic.Imaging.Codecs.Gif;
using Pragmatic.Imaging.Codecs.WebP;
using Pragmatic.Testing.Assertions;
using SkiaSharp;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     An animated GIF, WebP or APNG through <see cref="ImageAnimation" />: resized, it keeps its frame count, delays and
///     play count, each frame resized as a single image would be; written back as GIF or WebP, Skia, a reader this module
///     shares no code with, reads the same frames, durations and repetitions. The limits bound every frame together.
/// </summary>
public class AnAnimationKeepsItsFramesThroughThePipelineTests
{
    private static readonly string References = Path.Combine(AppContext.BaseDirectory, "References", "Animation");

    private static byte[] Read(string name) => File.ReadAllBytes(Path.Combine(References, name));

    [Theory]
    [InlineData("panning-forever.gif", 5, 0, ImageFormat.Gif)]
    [InlineData("sprite-background.gif", 4, 4, ImageFormat.Gif)]
    [InlineData("flat-once.gif", 3, 1, ImageFormat.Gif)]
    [InlineData("sprite-lossy.webp", 4, 2, ImageFormat.WebP)]
    [InlineData("panning-lossless.webp", 5, 0, ImageFormat.WebP)]
    [InlineData("sprite-background.apng", 4, 3, ImageFormat.Png)]
    [InlineData("default-image.apng", 2, 1, ImageFormat.Png)]
    public void A_resized_animation_keeps_its_frames_delays_and_play_count(string name, int frames, int plays, ImageFormat format)
    {
        using var animation = ImageAnimation.Load(Read(name));
        var delays = animation.Delays;
        animation.FrameCount.Should().Be(frames);
        animation.PlayCount.Should().Be(plays);

        animation.Resize(30, 20);

        animation.Width.Should().Be(30u);
        animation.Height.Should().Be(20u);
        animation.FrameCount.Should().Be(frames);
        animation.Delays.Should().Equal(delays);
        animation.PlayCount.Should().Be(plays);
        using var written = ImageAnimation.Load(animation.Encode(format));
        written.FrameCount.Should().Be(frames);
        written.Delays.Should().Equal(delays);
        written.PlayCount.Should().Be(plays);
    }

    [Theory]
    [InlineData("overlay-previous.apng", ImageFormat.Png)]
    [InlineData("blend-assembled.webp", ImageFormat.WebP)]
    [InlineData("panning-lossless.webp", ImageFormat.Png)]
    public void A_webp_or_apng_written_reads_back_with_the_same_pixels(string name, ImageFormat format)
    {
        using var animation = ImageAnimation.Load(Read(name));

        using var written = ImageAnimation.Load(animation.Encode(format));

        written.FrameCount.Should().Be(animation.FrameCount);
        for (var n = 0; n < animation.FrameCount; n++)
        {
            using var expected = animation.Frame(n);
            using var actual = written.Frame(n);
            actual.Encode(ImageFormat.Png).Should().Equal(expected.Encode(ImageFormat.Png), $"frame {n}");
        }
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

    // Skia reads no APNG animation: an APNG written is checked against the decoder, read back above.
    [Theory]
    [InlineData("panning-forever.gif", ImageFormat.Gif)]
    [InlineData("sprite-background.gif", ImageFormat.Gif)]
    [InlineData("overlay-previous.gif", ImageFormat.Gif)]
    [InlineData("flat-once.gif", ImageFormat.Gif)]
    [InlineData("assembled.gif", ImageFormat.Gif)]
    [InlineData("panning-forever.gif", ImageFormat.WebP)]
    [InlineData("sprite-lossy.webp", ImageFormat.WebP)]
    [InlineData("blend-assembled.webp", ImageFormat.WebP)]
    [InlineData("overlay-previous.apng", ImageFormat.WebP)]
    [InlineData("default-image.apng", ImageFormat.WebP)]
    public void Skia_reads_the_written_animation_as_this_module_does(string name, ImageFormat format)
    {
        using var animation = ImageAnimation.Load(Read(name));
        animation.Resize(30, 20);

        var written = animation.Encode(format);

        using var mine = format == ImageFormat.Gif ? GifDecoder.DecodeAnimation(written) : WebPDecoder.DecodeAnimation(written);
        using var codec = SKCodec.Create(SKData.CreateCopy(written)) ?? throw new InvalidOperationException("Skia cannot read the animation.");
        codec.FrameCount.Should().Be(mine.Frames.Count);
        codec.FrameInfo.Select(f => f.Duration).Should().Equal(mine.Frames.Select(f => (int)f.Delay.TotalMilliseconds));
        // Skia counts repetitions after the first play, -1 for forever.
        codec.RepetitionCount.Should().Be(mine.PlayCount == Codecs.Animations.Animation.Forever ? -1 : mine.PlayCount - 1);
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
    public void A_format_with_no_frames_is_not_read_as_an_animation()
    {
        using var animation = ImageAnimation.Load(Read("flat-once.gif"));
        using var first = animation.Frame(0);
        var jpeg = first.Encode(ImageFormat.Jpeg);

        var load = () => ImageAnimation.Load(jpeg);

        load.Should().Throw<ImagingException>().Which.Reason.Should().Be(ImagingError.UnsupportedFormat);
    }

    [Fact]
    public void A_png_that_is_not_animated_is_one_frame_played_once()
    {
        using var animation = ImageAnimation.Load(Read("flat-once.gif"));
        using var first = animation.Frame(0);
        var png = first.Encode(ImageFormat.Png);

        using var read = ImageAnimation.Load(png);

        read.FrameCount.Should().Be(1);
        read.PlayCount.Should().Be(1);
        using var frame = read.Frame(0);
        frame.Encode(ImageFormat.Png).Should().Equal(png);
    }

    [Fact]
    public void An_animation_is_written_as_gif_webp_or_png_only()
    {
        using var animation = ImageAnimation.Load(Read("flat-once.gif"));

        var encode = () => animation.Encode(ImageFormat.Bmp);

        encode.Should().Throw<ImagingException>().Which.Reason.Should().Be(ImagingError.UnsupportedFormat);
    }

    [Theory]
    [InlineData("sprite-lossy.webp", 300)]
    [InlineData("overlay-previous.apng", 300)]
    public void A_truncated_webp_or_apng_is_a_decode_error(string name, int length)
    {
        var file = Read(name);

        var load = () => ImageAnimation.Load(file.AsSpan(0, length).ToArray());

        load.Should().Throw<ImagingException>().Which.Reason.Should().Be(ImagingError.DecodeFailed);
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

        using var animation = new Animation(list, playCount: 0);
        return GifEncoder.EncodeAnimation(animation);
    }
}
