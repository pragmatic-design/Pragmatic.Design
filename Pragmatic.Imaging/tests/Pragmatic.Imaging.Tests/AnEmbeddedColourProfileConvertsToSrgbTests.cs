using System.Runtime.InteropServices;
using Pragmatic.Testing.Assertions;
using Pragmatic.Testing.Visual;
using SkiaSharp;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     A file with an ICC profile loads as sRGB: the colours the profile describes, not its raw numbers read as if they
///     were sRGB. The chart's 256 patches, tagged with each profile, are compared with what LittleCMS makes of them
///     (its built-in sRGB, relative colorimetric), patch by patch, within ΔE2000 1: a difference no one sees side by side.
///     scripts/visual-references.py icc made the charts and the conversions; Skia reads both ends.
/// </summary>
public class AnEmbeddedColourProfileConvertsToSrgbTests
{
    private const int Patch = 8;
    private const double Tolerance = 1.0;

    private static readonly string Files = Path.Combine(AppContext.BaseDirectory, "References", "Icc");

    [Fact]
    public void TheFiles_AreEachListedWithTheirProvenance() => ReferenceManifest.AssertComplete(Files);

    [Theory]
    [InlineData("AdobeCompat-v2")] // a gamma as 'curv', version 2
    [InlineData("AdobeCompat-v4")] // the same gamma as 'para', version 4
    [InlineData("DisplayP3-v4")] // the sRGB parametric curve, wider primaries
    [InlineData("ProPhoto-v4")]
    [InlineData("Rec2020-v4")]
    [InlineData("sRGB-v2-micro")] // a tabulated 'curv' with few points
    public void A_png_with_a_profile_loads_as_the_colours_littlecms_gives(string profile) =>
        AssertMatches($"chart-{profile}.png", $"chart-{profile}-srgb.png");

    [Theory]
    [InlineData("AdobeCompat-v4")]
    [InlineData("DisplayP3-v4")]
    public void A_jpeg_with_a_profile_loads_as_the_colours_littlecms_gives(string profile) =>
        AssertMatches($"chart-{profile}.jpg", $"chart-{profile}-jpeg-srgb.png");

    [Theory]
    [InlineData("Lut-mft2-XYZ-v2")] // lut16Type, XYZ connection space
    [InlineData("Lut-mft1-Lab-v2")] // lut8Type, Lab
    [InlineData("Lut-mAB-Lab-v4")] // lutAtoBType: A curves, a CLUT, B curves, Lab in the version 4 encoding
    public void A_png_with_a_lut_profile_loads_as_the_colours_littlecms_gives(string profile) =>
        AssertMatches($"chart-{profile}.png", $"chart-{profile}-srgb.png");

    [Theory]
    [InlineData("Grey-g18")] // a gamma of 1.8, written by the reference script: the levels move
    [InlineData("sGrey-v4")] // sRGB's curve: next to nothing moves
    public void A_grey_png_with_a_grey_profile_loads_as_the_levels_littlecms_gives(string profile) =>
        AssertMatches($"grey-{profile}.png", $"grey-{profile}-srgb.png");

    [Theory]
    [InlineData("Grey-g18")]
    [InlineData("sGrey-v4")]
    public void A_grey_jpeg_with_a_grey_profile_loads_as_the_levels_littlecms_gives(string profile) =>
        AssertMatches($"grey-{profile}.jpg", $"grey-{profile}-jpeg-srgb.png");

    /// <summary>The file loaded with <paramref name="options" /> against LittleCMS's conversion, patch by patch, within ΔE2000 1.</summary>
    internal static void AssertMatches(string file, string reference, ImagingOptions? options = null)
    {
        using var pipeline = ImagePipeline.Load(File.ReadAllBytes(Path.Combine(Files, file)), options);
        var actual = DecodeWithSkia(pipeline.Encode(ImageFormat.Png));
        var expected = DecodeWithSkia(File.ReadAllBytes(Path.Combine(Files, reference)));
        (actual.Width, actual.Height).Should().Be((expected.Width, expected.Height));

        var worst = 0.0;
        var where = "";
        for (var py = 0; py < expected.Height / Patch; py++)
        {
            for (var px = 0; px < expected.Width / Patch; px++)
            {
                var (x, y) = (px * Patch + Patch / 2, py * Patch + Patch / 2);
                var a = Pixel(actual, x, y);
                var e = Pixel(expected, x, y);
                var difference = DeltaE2000.Between(CieLab.FromSrgb(a.R, a.G, a.B), CieLab.FromSrgb(e.R, e.G, e.B));
                if (difference > worst)
                    (worst, where) = (difference, $"patch ({px}, {py}): {a} where LittleCMS gives {e}");
            }
        }

        worst.Should().BeLessThanOrEqualTo(Tolerance, $"{file}: the worst patch is {worst:F2} apart, {where}");
    }

    private static (byte R, byte G, byte B) Pixel(RgbaImage image, int x, int y)
    {
        var i = (y * image.Width + x) * 4;
        return (image.Pixels[i], image.Pixels[i + 1], image.Pixels[i + 2]);
    }

    internal static RgbaImage DecodeWithSkia(byte[] encoded)
    {
        using var data = SKData.CreateCopy(encoded);
        using var codec = SKCodec.Create(data) ?? throw new InvalidOperationException("Skia cannot read the bytes.");
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var bitmap = new SKBitmap(info);
        var result = codec.GetPixels(info, bitmap.GetPixels());
        if (result != SKCodecResult.Success)
            throw new InvalidOperationException($"Skia decode: {result}.");
        var pixels = new byte[info.BytesSize];
        Marshal.Copy(bitmap.GetPixels(), pixels, 0, pixels.Length);
        return new RgbaImage(info.Width, info.Height, pixels);
    }
}
