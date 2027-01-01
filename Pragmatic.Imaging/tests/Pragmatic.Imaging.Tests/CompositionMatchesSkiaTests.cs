using System.Buffers;
using System.Runtime.InteropServices;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Imaging.Codecs.Transforms;
using Pragmatic.Testing.Assertions;
using SkiaSharp;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     Composition against Skia, the oracle: an overlay with an alpha ramp drawn over a photograph in each blend mode and at
///     two opacities, half off the edge; the same over a translucent photograph; a mask through Skia's luma filter and
///     destination-in; a watermark at each anchor and tiled, at positions this test works out itself. Skia keeps its pixels
///     premultiplied in bytes, so results are compared premultiplied.
/// </summary>
/// <remarks>
///     Tolerances, measured: Skia rounds the overlay to premultiplied bytes before it blends, and the blend back to bytes
///     after, in an 8-bit pipeline. Over an opaque photograph no sample differs by more than two steps. Over a translucent
///     one the mean stays between 0.13 and 0.34 steps across the modes, and seven samples of 2.2 million, in normal mode at
///     0.6, differ by three. The mean is bounded too, so an error that shifts every pixel by less than the worst case still
///     fails.
/// </remarks>
public class CompositionMatchesSkiaTests
{
    private const int Worst = 2;
    private const int TranslucentWorst = 3;
    private const double Mean = 0.5;

    private static readonly string Photographs = Path.Combine(AppContext.BaseDirectory, "References", "Photographs");

    public static TheoryData<BlendMode, float> Modes()
    {
        var data = new TheoryData<BlendMode, float>();
        foreach (var mode in Enum.GetValues<BlendMode>())
        {
            data.Add(mode, 1f);
            data.Add(mode, 0.6f);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Each_blend_mode_over_an_opaque_photograph_matches(BlendMode mode, float opacity)
    {
        using var image = Photo("astronaut.png");
        using var overlay = Ramped(Photo("chelsea.png"));
        var expected = Skia(image, overlay, -40, 300, opacity, Skia(mode));

        ImageComposition.Composite(image, overlay, -40, 300, opacity, mode);

        AssertClose(Premultiplied(image), expected, Worst, $"{mode} at {opacity}");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Each_blend_mode_over_a_translucent_photograph_matches(BlendMode mode, float opacity)
    {
        // The backdrop as Skia holds it, premultiplied bytes: at low alpha those hold its colour coarsely, and overlay switches
        // formula at a colour of one half, so a backdrop Skia sees on the other side would differ by more than rounding.
        using var ramped = Ramped(Photo("coffee.png"), vertical: true);
        using var image = Unpremultiplied(Premultiplied(ramped), ramped.Width, ramped.Height);
        using var overlay = Ramped(Photo("chelsea.png"));
        var expected = Skia(image, overlay, 100, 50, opacity, Skia(mode));

        ImageComposition.Composite(image, overlay, 100, 50, opacity, mode);

        AssertClose(Premultiplied(image), expected, TranslucentWorst, $"{mode} at {opacity}");
    }

    [Fact]
    public void A_mask_matches_skias_luma_destination_in()
    {
        using var image = Ramped(Photo("chelsea.png"), vertical: true);
        using var coffee = Photo("coffee.png");
        using var mask = Ramped(PixelGeometry.Crop(coffee, 60, 40, image.Width, image.Height));

        var expected = SkiaMask(image, mask);
        ImageComposition.Mask(image, mask);

        AssertClose(Premultiplied(image), expected, Worst, "mask");
    }

    public static TheoryData<WatermarkPosition> Positions()
    {
        var data = new TheoryData<WatermarkPosition>();
        foreach (var position in Enum.GetValues<WatermarkPosition>())
            data.Add(position);
        return data;
    }

    [Theory]
    [MemberData(nameof(Positions))]
    public void A_watermark_lands_where_its_position_says(WatermarkPosition position)
    {
        const int margin = 12;
        using var image = Photo("astronaut.png");
        using var coffee = Photo("coffee.png");
        using var mark = Ramped(PixelGeometry.Crop(coffee, 200, 100, 150, 70));
        var expected = Premultiplied(image);
        foreach (var (x, y) in Placements(position, image.Width, image.Height, mark.Width, mark.Height, margin))
        {
            using var step = Unpremultiplied(expected, image.Width, image.Height);
            expected = Skia(step, mark, x, y, 0.5f, SKBlendMode.SrcOver);
        }

        ImageComposition.Watermark(image, mark, position, margin, 0.5f);

        AssertClose(Premultiplied(image), expected, Worst, position.ToString());
    }

    [Fact]
    public void Sixteen_bit_and_float_images_give_the_eight_bit_result()
    {
        using var eight = Ramped(Photo("coffee.png"), vertical: true);
        using var overlay = Ramped(Photo("chelsea.png"));
        using var sixteen = Deepen(eight, PixelFormat.Rgba16);
        using var single = Deepen(eight, PixelFormat.RgbaFloat);
        using var floatOverlay = Deepen(overlay, PixelFormat.RgbaFloat);

        ImageComposition.Composite(eight, overlay, 100, 50, 0.6f, BlendMode.Overlay);
        ImageComposition.Composite(sixteen, floatOverlay, 100, 50, 0.6f, BlendMode.Overlay);
        ImageComposition.Composite(single, overlay, 100, 50, 0.6f, BlendMode.Overlay);

        var words = MemoryMarshal.Cast<byte, ushort>(sixteen.Pixels);
        var floats = MemoryMarshal.Cast<byte, float>(single.Pixels);
        for (var i = 0; i < eight.Pixels.Length; i++)
        {
            Math.Abs(words[i] / 257f - eight.Pixels[i]).Should().BeLessThanOrEqualTo(1f, $"16-bit at sample {i}");
            Math.Abs(floats[i] * 255f - eight.Pixels[i]).Should().BeLessThanOrEqualTo(1f, $"float at sample {i}");
        }
    }

    [Fact]
    public void A_grey_image_takes_the_luma_of_the_colour_result()
    {
        using var colour = Photo("astronaut.png");
        PixelAdjustments.Grayscale(colour);
        using var grey = new PixelBuffer(colour.Width, colour.Height, PixelFormat.Gray8);
        for (var i = 0; i < grey.Pixels.Length; i++)
            grey.Pixels[i] = colour.Pixels[i * 4];
        // A coloured overlay, so the red channel a grey format would otherwise keep is far from the luma.
        using var overlay = Ramped(Photo("coffee.png"));
        ColourMatrix.Saturate(overlay, 2.5f);

        ImageComposition.Composite(colour, overlay, 30, 30, 0.8f, BlendMode.Multiply);
        ImageComposition.Composite(grey, overlay, 30, 30, 0.8f, BlendMode.Multiply);
        PixelAdjustments.Grayscale(colour);

        for (var i = 0; i < grey.Pixels.Length; i++)
            Math.Abs(grey.Pixels[i] - colour.Pixels[i * 4]).Should().BeLessThanOrEqualTo(1, $"pixel {i}");
    }

    [Fact]
    public void An_overlay_wholly_outside_or_fully_transparent_changes_nothing()
    {
        using var image = Photo("astronaut.png");
        var before = image.Pixels.ToArray();
        using var overlay = Photo("chelsea.png");

        ImageComposition.Composite(image, overlay, image.Width, 0);
        ImageComposition.Composite(image, overlay, -overlay.Width, 0);
        ImageComposition.Composite(image, overlay, 0, 0, 0f);
        ImageComposition.Composite(image, overlay, int.MaxValue, int.MinValue);

        image.Pixels.ToArray().Should().Equal(before);
    }

    [Fact]
    public void The_pipeline_composites_masks_and_watermarks_as_the_core_does()
    {
        using var coffee = Photo("coffee.png");
        using var overlay = Ramped(PixelGeometry.Crop(coffee, 0, 0, 200, 150));
        using var mask = Ramped(PixelGeometry.Crop(coffee, 0, 0, 512, 400), vertical: true);
        using var expected = Photo("astronaut.png");
        using var cut = PixelGeometry.Crop(expected, 0, 0, 512, 400);
        ImageComposition.Composite(cut, overlay, 300, -20, 0.7f, BlendMode.Screen);
        ImageComposition.Watermark(cut, overlay, WatermarkPosition.BottomRight, 8, 0.4f);
        ImageComposition.Mask(cut, mask);

        using var pipeline = ImagePipeline.Load(File.ReadAllBytes(Path.Combine(Photographs, "astronaut.png")));
        using var overlayPipeline = ImagePipeline.Load(Png(overlay));
        using var maskPipeline = ImagePipeline.Load(Png(mask));
        var encoded = pipeline.Crop(0, 0, 512, 400)
            .Composite(overlayPipeline, 300, -20, 0.7f, BlendMode.Screen)
            .Watermark(overlayPipeline, WatermarkPosition.BottomRight, 8, 0.4f)
            .Mask(maskPipeline)
            .Encode(ImageFormat.Png);

        using var actual = PngDecoder.Decode(encoded);
        actual.Pixels.ToArray().Should().Equal(cut.Pixels.ToArray());
    }

    [Fact]
    public void Compositing_allocates_nothing_on_the_thread_even_after_a_collection()
    {
        // Enum.IsDefined reads a cache the runtime holds weakly: after any collection it is rebuilt on the calling thread,
        // 256 B, so a watermark allocated whenever a collection fell between its tiles, which under load is most calls.
        // Collecting first makes that case happen on every run.
        using var image = new PixelBuffer(100, 10);
        using var overlay = new PixelBuffer(50, 10);
        using var mask = new PixelBuffer(100, 10);
        ImageComposition.Composite(image, overlay, 0, 0, 0.5f, BlendMode.Screen);
        ImageComposition.Mask(image, mask);
        ImageComposition.Watermark(image, overlay, WatermarkPosition.Tiled, 4, 0.5f);

        GC.Collect();
        // The shared pool's trim runs on the finalizer thread after a full collection, and under memory pressure it
        // releases every row it holds: the runtime taking memory back, not an allocation of the composition's. Waiting
        // for it and refilling the pool with the rows the calls rent, without calling them, keeps the cache above cold.
        GC.WaitForPendingFinalizers();
        RefillPool(overlay.Width * 4);
        RefillPool(image.Width * 4);
        var before = GC.GetAllocatedBytesForCurrentThread();
        ImageComposition.Composite(image, overlay, 0, 0, 0.5f, BlendMode.Screen);
        ImageComposition.Mask(image, mask);
        ImageComposition.Watermark(image, overlay, WatermarkPosition.Tiled, 4, 0.5f);

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().Be(0);
    }

    // Each call rents two rows of a length at once, so the pool is given two back.
    private static void RefillPool(int length)
    {
        var first = ArrayPool<float>.Shared.Rent(length);
        var second = ArrayPool<float>.Shared.Rent(length);
        ArrayPool<float>.Shared.Return(first);
        ArrayPool<float>.Shared.Return(second);
    }

    [Fact]
    public void An_argument_outside_its_range_is_refused()
    {
        using var image = new PixelBuffer(4, 4);
        using var other = new PixelBuffer(3, 4);
        using var opaque = new PixelBuffer(4, 4, PixelFormat.Rgb8);

        Assert.Throws<ArgumentOutOfRangeException>(() => ImageComposition.Composite(image, other, 0, 0, 1.5f));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageComposition.Composite(image, other, 0, 0, float.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageComposition.Composite(image, other, 0, 0, 1f, (BlendMode)42));
        Assert.Throws<ArgumentException>(() => ImageComposition.Mask(image, other));
        Assert.Throws<ArgumentException>(() => ImageComposition.Mask(opaque, image));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageComposition.Watermark(image, other, WatermarkPosition.Center, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageComposition.Watermark(image, other, (WatermarkPosition)42));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageComposition.Watermark(image, other, WatermarkPosition.Tiled, 10, 2f));
    }

    // Worked out here from the documentation, not from the code under test.
    private static IEnumerable<(int X, int Y)> Placements(WatermarkPosition position, int width, int height, int markWidth, int markHeight, int margin)
    {
        if (position == WatermarkPosition.Tiled)
        {
            for (var y = margin; y < height; y += markHeight + margin)
            {
                for (var x = margin; x < width; x += markWidth + margin)
                    yield return (x, y);
            }

            yield break;
        }

        var name = position.ToString();
        var x0 = name.EndsWith("Left", StringComparison.Ordinal) ? margin
            : name.EndsWith("Right", StringComparison.Ordinal) ? width - markWidth - margin
            : (width - markWidth) / 2;
        var y0 = name.StartsWith("Top", StringComparison.Ordinal) ? margin
            : name.StartsWith("Bottom", StringComparison.Ordinal) ? height - markHeight - margin
            : (height - markHeight) / 2;
        yield return (x0, y0);
    }

    private static SKBlendMode Skia(BlendMode mode) => mode switch
    {
        BlendMode.Normal => SKBlendMode.SrcOver,
        BlendMode.Multiply => SKBlendMode.Multiply,
        BlendMode.Screen => SKBlendMode.Screen,
        BlendMode.Overlay => SKBlendMode.Overlay,
        BlendMode.Darken => SKBlendMode.Darken,
        _ => SKBlendMode.Lighten,
    };

    // The destination and overlay go in straight; what comes out is Skia's premultiplied surface.
    private static byte[] Skia(PixelBuffer destination, PixelBuffer overlay, int x, int y, float opacity, SKBlendMode mode)
    {
        using var target = Target(destination);
        using var image = Image(overlay);
        using (var canvas = new SKCanvas(target))
        using (var paint = new SKPaint { BlendMode = mode, Color = new SKColor(255, 255, 255, (byte)Math.Round(opacity * 255)) })
            canvas.DrawImage(image, x, y, new SKSamplingOptions(SKFilterMode.Nearest), paint);
        return Bytes(target);
    }

    private static byte[] SkiaMask(PixelBuffer destination, PixelBuffer mask)
    {
        using var target = Target(destination);
        using var image = Image(mask);
        using (var canvas = new SKCanvas(target))
        using (var paint = new SKPaint { BlendMode = SKBlendMode.DstIn, ColorFilter = SKColorFilter.CreateLumaColor() })
            canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest), paint);
        return Bytes(target);
    }

    private static SKBitmap Target(PixelBuffer destination)
    {
        var target = new SKBitmap(new SKImageInfo(destination.Width, destination.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var image = Image(destination);
        using var canvas = new SKCanvas(target);
        using var paint = new SKPaint { BlendMode = SKBlendMode.Src };
        canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest), paint);
        return target;
    }

    private static SKImage Image(PixelBuffer straight)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(straight.Width, straight.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        Marshal.Copy(straight.Pixels.ToArray(), 0, bitmap.GetPixels(), straight.ByteLength);
        return SKImage.FromBitmap(bitmap.Copy());
    }

    private static byte[] Bytes(SKBitmap bitmap)
    {
        var result = new byte[bitmap.ByteCount];
        Marshal.Copy(bitmap.GetPixels(), result, 0, result.Length);
        return result;
    }

    private static byte[] Premultiplied(PixelBuffer image)
    {
        var pixels = image.Pixels;
        var result = new byte[pixels.Length];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var a = pixels[i + 3];
            for (var c = 0; c < 3; c++)
                result[i + c] = (byte)((pixels[i + c] * a + 127) / 255);
            result[i + 3] = a;
        }

        return result;
    }

    private static PixelBuffer Unpremultiplied(byte[] premultiplied, int width, int height)
    {
        var image = new PixelBuffer(width, height);
        var pixels = image.Pixels;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var a = premultiplied[i + 3];
            for (var c = 0; c < 3; c++)
                pixels[i + c] = a == 0 ? (byte)0 : (byte)Math.Min(255, (premultiplied[i + c] * 255 + a / 2) / a);
            pixels[i + 3] = a;
        }

        return image;
    }

    private static void AssertClose(byte[] actual, byte[] expected, int worst, string because)
    {
        actual.Length.Should().Be(expected.Length);
        var largest = 0;
        var total = 0L;
        for (var i = 0; i < actual.Length; i++)
        {
            var difference = Math.Abs(actual[i] - expected[i]);
            largest = Math.Max(largest, difference);
            total += difference;
        }

        largest.Should().BeLessThanOrEqualTo(worst, because);
        ((double)total / actual.Length).Should().BeLessThanOrEqualTo(Mean, because);
    }

    // An alpha ramp from 0 to 255 across the image, or down it.
    private static PixelBuffer Ramped(PixelBuffer image, bool vertical = false)
    {
        for (var y = 0; y < image.Height; y++)
        {
            var row = image.Row(y);
            for (var x = 0; x < image.Width; x++)
                row[x * 4 + 3] = (byte)(vertical ? y * 255 / (image.Height - 1) : x * 255 / (image.Width - 1));
        }

        return image;
    }

    private static PixelBuffer Deepen(PixelBuffer eight, PixelFormat format)
    {
        var deep = new PixelBuffer(eight.Width, eight.Height, format);
        if (format == PixelFormat.Rgba16)
        {
            var words = MemoryMarshal.Cast<byte, ushort>(deep.Pixels);
            for (var i = 0; i < eight.Pixels.Length; i++)
                words[i] = (ushort)(eight.Pixels[i] * 257);
        }
        else
        {
            var floats = MemoryMarshal.Cast<byte, float>(deep.Pixels);
            for (var i = 0; i < eight.Pixels.Length; i++)
                floats[i] = eight.Pixels[i] / 255f;
        }

        return deep;
    }

    private static byte[] Png(PixelBuffer image)
    {
        using var output = new MemoryStream();
        PngEncoder.Write(image, output);
        return output.ToArray();
    }

    private static PixelBuffer Photo(string name) => PngDecoder.Decode(File.ReadAllBytes(Path.Combine(Photographs, name)));
}
