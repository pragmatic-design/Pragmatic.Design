using Pragmatic.Testing.Assertions;
using Pragmatic.Testing.Visual;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     A CMYK or YCCK JPEG with a CMYK profile loads as the colours the profile describes: its inks through the profile's
///     four-input table to sRGB, against what LittleCMS makes of the inks Pillow decoded (its built-in sRGB, 17-point
///     resampling), patch by patch within ΔE2000 1. Without the profile the file reads as an uncalibrated Adobe file, up to
///     ΔE2000 30 from these. The profiles model a printer and are written by scripts/visual-references.py icc, which made
///     the charts and the conversions; Skia reads both ends.
/// </summary>
public class ACmykJpegConvertsThroughItsProfileTests
{
    private const int Patch = 8;

    private static readonly string Files = Path.Combine(AppContext.BaseDirectory, "References", "Icc");

    [Theory]
    [InlineData("Cmyk-mft2-Lab-v2")] // lut16Type of four inputs, version 2's 16-bit Lab
    [InlineData("Cmyk-mAB-Lab-v4")] // lutAtoBType of four inputs: A curves, a CLUT, B curves, version 4's Lab
    public void A_cmyk_jpeg_with_a_cmyk_profile_loads_as_the_colours_littlecms_gives(string profile) =>
        AnEmbeddedColourProfileConvertsToSrgbTests.AssertMatches($"chart-{profile}.jpg", $"chart-{profile}-jpeg-srgb.png");

    [Theory]
    [InlineData("Cmyk-mft2-Lab-v2", "perceptual")] // black-point compensation, forced: the device's black, all four inks
    [InlineData("Cmyk-mAB-Lab-v4", "perceptual")] // version 4: ICC's perceptual black
    [InlineData("Cmyk-mft2-Lab-v2", "relative-bpc")] // a printer profile with no B2A0 has no black point to compensate
    [InlineData("Cmyk-mAB-Lab-v4", "relative-bpc")]
    // With a B2A0 (#1095), the black point is black through it and back: the ink-limited black, lighter than all four inks.
    // Lab 0 for version 2; ICC's perceptual black for version 4, where LittleCMS's round trip compensates on the way in.
    [InlineData("Cmyk-mft2-Lab-v2-B2A-mft2", "relative-bpc")] // lut16Type B2A0, version 2's 16-bit Lab in
    [InlineData("Cmyk-mft2-Lab-v2-B2A-mft1", "relative-bpc")] // lut8Type B2A0
    [InlineData("Cmyk-mAB-Lab-v4-B2A-mBA", "relative-bpc")] // lutBtoAType B2A0: B curves, matrix, M curves, CLUT, A curves
    [InlineData("Cmyk-mft2-Lab-v2-B2A-mft2", "perceptual")] // the perceptual intent's black is the device's still
    [InlineData("Cmyk-mAB-Lab-v4-B2A-mBA", "perceptual")]
    public void A_cmyk_jpeg_loads_as_littlecms_converts_it_with_the_intent(string profile, string variant)
    {
        var options = new ImagingOptions
        {
            RenderingIntent = variant == "perceptual" ? RenderingIntent.Perceptual : RenderingIntent.RelativeColorimetric,
            BlackPointCompensation = variant == "relative-bpc",
        };

        AnEmbeddedColourProfileConvertsToSrgbTests.AssertMatches($"chart-{profile}.jpg", $"intent-{profile}-{variant}.png", options);
    }

    [Fact]
    public void A_thumbnail_of_a_cmyk_jpeg_with_a_cmyk_profile_is_converted_too()
    {
        // Half the chart's side: the DCT's reduction, each 8 x 8 patch a 4 x 4 one of the same colour.
        using var thumbnail = ImagePipeline.LoadThumbnail(File.ReadAllBytes(Path.Combine(Files, "chart-Cmyk-mft2-Lab-v2.jpg")), 64, 64);
        var actual = AnEmbeddedColourProfileConvertsToSrgbTests.DecodeWithSkia(thumbnail.Encode(ImageFormat.Png));
        var expected = AnEmbeddedColourProfileConvertsToSrgbTests.DecodeWithSkia(File.ReadAllBytes(Path.Combine(Files, "chart-Cmyk-mft2-Lab-v2-jpeg-srgb.png")));
        (actual.Width, actual.Height).Should().Be((expected.Width / 2, expected.Height / 2));

        var worst = 0.0;
        for (var py = 0; py < expected.Height / Patch; py++)
        {
            for (var px = 0; px < expected.Width / Patch; px++)
            {
                var a = Pixel(actual, px * Patch / 2 + Patch / 4, py * Patch / 2 + Patch / 4);
                var e = Pixel(expected, px * Patch + Patch / 2, py * Patch + Patch / 2);
                worst = Math.Max(worst, DeltaE2000.Between(CieLab.FromSrgb(a.R, a.G, a.B), CieLab.FromSrgb(e.R, e.G, e.B)));
            }
        }

        worst.Should().BeLessThanOrEqualTo(1.0, "the thumbnail's patches are the converted colours");
    }

    [Fact]
    public void A_ycck_jpeg_with_a_cmyk_profile_loads_as_the_colours_littlecms_gives()
    {
        using var pipeline = ImagePipeline.Load(File.ReadAllBytes(Path.Combine(Files, "chelsea-ycck-Cmyk-mft2-Lab-v2.jpg")));
        var actual = AnEmbeddedColourProfileConvertsToSrgbTests.DecodeWithSkia(pipeline.Encode(ImageFormat.Png));
        var expected = AnEmbeddedColourProfileConvertsToSrgbTests.DecodeWithSkia(File.ReadAllBytes(Path.Combine(Files, "chelsea-ycck-Cmyk-mft2-Lab-v2-srgb.png")));
        (actual.Width, actual.Height).Should().Be((expected.Width, expected.Height));

        // A photograph has no patches: every pixel, where the two decoders' samples can differ by a level. Measured: 0.023 on
        // average, 1.30 at the worst pixel; without the profile, 17.8 on average.
        var (worst, total) = (0.0, 0.0);
        for (var y = 0; y < expected.Height; y++)
        {
            for (var x = 0; x < expected.Width; x++)
            {
                var a = Pixel(actual, x, y);
                var e = Pixel(expected, x, y);
                var difference = DeltaE2000.Between(CieLab.FromSrgb(a.R, a.G, a.B), CieLab.FromSrgb(e.R, e.G, e.B));
                worst = Math.Max(worst, difference);
                total += difference;
            }
        }

        (total / (expected.Width * expected.Height)).Should().BeLessThanOrEqualTo(0.1, "on average the pixels are LittleCMS's");
        worst.Should().BeLessThanOrEqualTo(2.0, "no pixel is far from LittleCMS's");
    }

    [Fact]
    public void A_ycbcr_jpeg_with_a_cmyk_profile_loads_as_it_does_without_one()
    {
        // The profile describes inks the file does not have: it is ignored, as a browser ignores it, not read as RGB.
        var jpeg = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "References", "Jpeg", "chelsea-444.jpg"));
        var profile = File.ReadAllBytes(Path.Combine(Files, "Cmyk-mft2-Lab-v2.icc"));

        using var tagged = ImagePipeline.Load(WithProfile(jpeg, profile));
        using var plain = ImagePipeline.Load(jpeg);

        tagged.Encode(ImageFormat.Png).Should().Equal(plain.Encode(ImageFormat.Png));
    }

    // The JPEG with the profile in APP2 segments after its SOI, split and numbered as ICC.1 Annex B.4 marks them.
    private static byte[] WithProfile(byte[] jpeg, byte[] profile)
    {
        const int chunk = 65519;
        var count = (profile.Length + chunk - 1) / chunk;
        var output = new List<byte>(jpeg.AsSpan(0, 2).ToArray());
        for (var i = 0; i < count; i++)
        {
            var part = profile.AsSpan(i * chunk, Math.Min(chunk, profile.Length - i * chunk));
            var length = 2 + 14 + part.Length;
            output.AddRange([0xFF, 0xE2, (byte)(length >> 8), (byte)length, .."ICC_PROFILE\0"u8, (byte)(i + 1), (byte)count]);
            output.AddRange(part);
        }

        output.AddRange(jpeg.AsSpan(2));
        return [.. output];
    }

    private static (byte R, byte G, byte B) Pixel(RgbaImage image, int x, int y)
    {
        var i = (y * image.Width + x) * 4;
        return (image.Pixels[i], image.Pixels[i + 1], image.Pixels[i + 2]);
    }
}
