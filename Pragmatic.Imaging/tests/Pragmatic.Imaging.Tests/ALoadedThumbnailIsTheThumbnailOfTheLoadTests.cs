using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Color;
using Pragmatic.Imaging.Codecs.Jpeg;
using Pragmatic.Imaging.Codecs.Metadata;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Imaging.Codecs.Transforms;
using Pragmatic.Imaging.Tests.Exif;
using Pragmatic.Testing.Assertions;
using Pragmatic.Testing.Visual;
using SkiaSharp;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     <see cref="ImagePipeline.LoadThumbnail(byte[], uint, uint, ResizeFilter, bool, ImagingOptions?)" /> against the path it shortens,
///     <c>Load(…).Thumbnail(…)</c>, on the reference photographs encoded as JPEG by SkiaSharp (libjpeg-turbo, quality 92) and as PNG, at
///     three boxes that take the DCT's reduction to a half, a quarter and an eighth.
/// </summary>
/// <remarks>
///     A JPEG is decoded reduced and resized from there, so its pixels are held two ways: exactly to the core's reduced decode resized, which
///     shows the reduction is taken, and to the full decode resized within <see cref="ReducedAgainstFull" />, measured, which shows what it
///     costs. A PNG has no reduction: it must be the full path's, byte for byte.
/// </remarks>
public sealed class ALoadedThumbnailIsTheThumbnailOfTheLoadTests
{
    // Measured on the four photographs at the three boxes (2026-12-01): SSIM of luma 0.9938 to 1.0, largest colour sample difference
    // 0 to 57, on edges, where the DCT's block average and Lanczos's weights part most. Set a little outside. Measured again with the
    // halvings of odd sides symmetric (#1086, 2026-12-02): 0.9930 to 1.0 and 0 to 48, and every orientation 2 to 8 within the same
    // figures as orientation 1, which resizing before orienting reaches now that a mirror commutes with the resize.
    private static readonly VisualThresholds ReducedAgainstFull = new() { MinSsimLuma = 0.99, MaxAbsolute = 64 };

    private static readonly string Photographs = Path.Combine(AppContext.BaseDirectory, "References", "Photographs");

    private static readonly (uint Width, uint Height)[] Boxes = [(240, 240), (120, 120), (60, 60)];

    public static TheoryData<string> Names() => [.. Directory.EnumerateFiles(Photographs, "*.png").Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal)];

    [Theory]
    [MemberData(nameof(Names))]
    public void A_jpeg_is_decoded_reduced_then_resized(string name)
    {
        // Kept, a profile leaves the pixels as stored, which the core's decode returns too: rocket's JPEG carries the PNG's profile.
        var jpeg = SkiaJpeg(name);
        var keep = new ImagingOptions { ColorProfile = ColorProfileHandling.Keep };
        foreach (var (maxWidth, maxHeight) in Boxes)
        {
            using var loaded = ImagePipeline.LoadThumbnail(jpeg, maxWidth, maxHeight, options: keep);
            using var expected = ReducedThenResized(jpeg, (int)loaded.Width, (int)loaded.Height, out var scale);

            if (maxWidth == Boxes[^1].Width)
                scale.Should().NotBe(JpegScale.Full, $"{name} into {maxWidth} x {maxHeight} takes a reduction");
            Pixels(loaded).Should().Equal(expected.Pixels.ToArray());
        }
    }

    [Fact]
    public void A_profile_converted_row_by_row_gives_the_whole_images_bytes()
    {
        // rocket's JPEG carries the PNG's profile, which is not sRGB: the thumbnail converts it a row at a time on the way to the resize.
        var jpeg = SkiaJpeg("rocket.png");
        var profile = EmbeddedProfiles.FromJpeg(jpeg);
        Assert.NotNull(profile);

        using var loaded = ImagePipeline.LoadThumbnail(jpeg, 120, 120);

        var (sourceWidth, sourceHeight) = JpegDecoder.Identify(jpeg);
        var scale = JpegDecoder.ScaleToCover(sourceWidth, sourceHeight, (int)loaded.Width, (int)loaded.Height);
        using var reduced = JpegDecoder.Decode(jpeg, scale);
        SrgbConversion.Convert(reduced, profile!).Should().BeTrue();
        using var expected = Resampler.Resize(reduced, Geometry(sourceWidth, sourceHeight, scale), (int)loaded.Width, (int)loaded.Height);
        Pixels(loaded).Should().Equal(expected.Pixels.ToArray());
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void A_jpeg_thumbnail_has_the_loads_size_and_its_pixels_within_the_thresholds(string name)
    {
        var jpeg = SkiaJpeg(name);
        var table = new StringBuilder();
        foreach (var (maxWidth, maxHeight) in Boxes)
        {
            using var loaded = ImagePipeline.LoadThumbnail(jpeg, maxWidth, maxHeight);
            using var full = ImagePipeline.Load(jpeg).Thumbnail(maxWidth, maxHeight);

            (loaded.Width, loaded.Height).Should().Be((full.Width, full.Height));
            var actual = new RgbaImage((int)loaded.Width, (int)loaded.Height, Pixels(loaded));
            var reference = new RgbaImage((int)full.Width, (int)full.Height, Pixels(full));
            table.AppendLine(CultureInfo.InvariantCulture,
                $"{name} {maxWidth}x{maxHeight}: SSIM {Ssim.Luma(actual, reference):F4}, max {PixelDifference.Measure(actual, reference).MaxColour}");
            VisualComparison.AssertSimilar(actual, reference, ReducedAgainstFull, $"load-thumbnail-{Path.GetFileNameWithoutExtension(name)}-{maxWidth}");
        }

        Console.WriteLine(table);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void An_oriented_jpeg_thumbnail_has_the_loads_size_and_its_pixels_within_the_thresholds(string name)
    {
        // The load orients the whole image and resizes it; the thumbnail resizes the image as stored and orients the result. Every
        // orientation that is not 1, so the four that swap the axes resize the stored image to the transposed box.
        var plain = SkiaJpeg(name);
        var table = new StringBuilder();
        for (var orientation = 2; orientation <= 8; orientation++)
        {
            var jpeg = OrientedImages.WithOrientation(plain, orientation);
            foreach (var (maxWidth, maxHeight) in Boxes)
            {
                using var loaded = ImagePipeline.LoadThumbnail(jpeg, maxWidth, maxHeight);
                using var full = ImagePipeline.Load(jpeg).Thumbnail(maxWidth, maxHeight);

                (loaded.Width, loaded.Height).Should().Be((full.Width, full.Height));
                var actual = new RgbaImage((int)loaded.Width, (int)loaded.Height, Pixels(loaded));
                var reference = new RgbaImage((int)full.Width, (int)full.Height, Pixels(full));
                table.AppendLine(CultureInfo.InvariantCulture,
                    $"{name} orientation {orientation} {maxWidth}x{maxHeight}: SSIM {Ssim.Luma(actual, reference):F4}, max {PixelDifference.Measure(actual, reference).MaxColour}");
                VisualComparison.AssertSimilar(actual, reference, ReducedAgainstFull,
                    $"load-thumbnail-{Path.GetFileNameWithoutExtension(name)}-o{orientation}-{maxWidth}");
            }
        }

        Console.WriteLine(table);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void A_jpeg_thumbnail_written_in_one_pass_is_the_loads_file_byte_for_byte(string name)
    {
        // ImageConverter.Thumbnail into a JPEG decodes, resizes and encodes in one pass; the file must be the one the thumbnail the load
        // holds encodes to. Rocket's JPEG carries the PNG's profile: kept it is embedded, converted the rows are converted on the way.
        var jpeg = SkiaJpeg(name);
        foreach (var profile in (ColorProfileHandling[])[ColorProfileHandling.ConvertToSrgb, ColorProfileHandling.Keep])
        {
            var options = new ImagingOptions { ColorProfile = profile };
            foreach (var filter in (ResizeFilter[])[ResizeFilter.Lanczos3, ResizeFilter.Triangle])
            {
                foreach (var (maxWidth, maxHeight) in Boxes)
                {
                    foreach (var quality in (byte[])[50, 90])
                    {
                        using var loaded = ImagePipeline.LoadThumbnail(jpeg, maxWidth, maxHeight, filter, options: options);
                        var expected = loaded.Encode(ImageFormat.Jpeg, quality);

                        var actual = ImageConverter.Thumbnail(jpeg, maxWidth, maxHeight, ImageFormat.Jpeg, quality, filter, options);

                        actual.SequenceEqual(expected).Should().BeTrue($"{name} {profile} {filter} {maxWidth} at {quality}");
                    }
                }
            }
        }
    }

    [Fact]
    public void A_jpeg_thumbnail_with_an_orientation_written_as_a_jpeg_is_the_loads_file()
    {
        // Not written in one pass, since the orientation turns the whole thumbnail: the load's thumbnail, encoded.
        var jpeg = OrientedImages.WithOrientation(SkiaJpeg("chelsea.png"), 6);

        using var loaded = ImagePipeline.LoadThumbnail(jpeg, 120, 120);
        var expected = loaded.Encode(ImageFormat.Jpeg, 90);

        ImageConverter.Thumbnail(jpeg, 120, 120, ImageFormat.Jpeg).SequenceEqual(expected).Should().BeTrue();
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void A_png_thumbnail_is_the_loads_byte_for_byte(string name)
    {
        var png = File.ReadAllBytes(Path.Combine(Photographs, name));
        foreach (var (maxWidth, maxHeight) in Boxes)
        {
            using var loaded = ImagePipeline.LoadThumbnail(png, maxWidth, maxHeight);
            using var full = ImagePipeline.Load(png).Thumbnail(maxWidth, maxHeight);

            (loaded.Width, loaded.Height).Should().Be((full.Width, full.Height));
            Pixels(loaded).Should().Equal(Pixels(full));
        }
    }

    [Fact]
    public void An_orientation_that_swaps_the_axes_reduces_the_image_as_stored()
    {
        // Stored 32 x 16, shown 16 x 32 (orientation 6). Into 8 x 16 shown, the stored image need only cover 16 x 8: a half.
        // Read on the shown size, the box would ask the stored image to cover 8 x 16, which only the full size does.
        var jpeg = OrientedImages.Jpeg(6);

        using var loaded = ImagePipeline.LoadThumbnail(jpeg, 8, 16);

        (loaded.Width, loaded.Height).Should().Be((8u, 16u));
        using var reduced = JpegDecoder.Decode(jpeg, JpegScale.Half);
        using var oriented = ExifOrientation.Apply(reduced, 6);
        Pixels(loaded).Should().Equal(oriented.Pixels.ToArray());
    }

    [Fact]
    public void The_loads_limits_apply_to_the_whole_image()
    {
        var jpeg = SkiaJpeg("coffee.png");
        // coffee is 600 wide: its 60-pixel thumbnail is decoded at an eighth, 75 wide, yet the limit is the image's.
        var options = new ImagingOptions { MaxWidth = 500 };

        var thrown = Assert.Throws<ImagingException>(() => ImagePipeline.LoadThumbnail(jpeg, 60, 60, options: options));
        thrown.Reason.Should().Be(ImagingError.MaxWidthExceeded);
    }

    private static PixelBuffer ReducedThenResized(byte[] jpeg, int width, int height, out JpegScale scale)
    {
        var (sourceWidth, sourceHeight) = JpegDecoder.Identify(jpeg);
        scale = JpegDecoder.ScaleToCover(sourceWidth, sourceHeight, width, height);
        using var reduced = JpegDecoder.Decode(jpeg, scale);
        return Resampler.Resize(reduced, Geometry(sourceWidth, sourceHeight, scale), width, height);
    }

    // The reduced decode on the image as stored, which the thumbnail's resize spans (#1086).
    private static (AxisGeometry, AxisGeometry) Geometry(int sourceWidth, int sourceHeight, JpegScale scale) =>
        (AxisGeometry.Reduced(sourceWidth, (int)scale), AxisGeometry.Reduced(sourceHeight, (int)scale));

    private static byte[] Pixels(ImagePipeline pipeline)
    {
        using var decoded = PngDecoder.Decode(pipeline.Encode());
        return decoded.Pixels.ToArray();
    }

    /// <summary>The photograph as SkiaSharp (libjpeg-turbo) writes it at quality 92: a JPEG no part of this module produced.</summary>
    private static byte[] SkiaJpeg(string name)
    {
        using var bitmap = SKBitmap.Decode(Path.Combine(Photographs, name));
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 92);
        return data.ToArray();
    }
}
