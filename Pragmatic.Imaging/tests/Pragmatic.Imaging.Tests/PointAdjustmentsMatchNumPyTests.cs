using System.Globalization;
using System.Runtime.InteropServices;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Imaging.Codecs.Transforms;
using Pragmatic.Testing.Assertions;
using Pragmatic.Testing.Visual;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     Gamma, levels, curves and threshold against the photographs NumPy and SciPy adjusted (References/Operations,
///     <c>scripts/visual-references.py operations</c>), the functions written there from their definitions and a curve
///     from SciPy's <c>PchipInterpolator</c>. Tolerance: one 8-bit step, as single and double precision round apart at a
///     half; none for threshold, whose luma is integer on both sides. Then the same from 16-bit and float pixels, a curve
///     through its own points, and arguments refused.
/// </summary>
public class PointAdjustmentsMatchNumPyTests
{
    private static readonly string Operations = Path.Combine(AppContext.BaseDirectory, "References", "Operations");
    private static readonly string Photographs = Path.Combine(AppContext.BaseDirectory, "References", "Photographs");

    // Each reference: the photograph, and the adjustment as the script names it.
    public static TheoryData<string, string> References() => new()
    {
        { "gamma-2.2", "astronaut.png" },
        { "gamma-0.5", "coffee.png" },
        { "levels-30-220-1.3-10-240", "astronaut.png" },
        { "levels-0-128", "coffee.png" },
        { "curves-s", "astronaut.png" },
        { "curves-inverse", "coffee.png" },
        { "curves-peak", "chelsea.png" },
        { "threshold-128", "astronaut.png" },
        { "threshold-90", "coffee.png" },
    };

    [Fact]
    public void TheFiles_AreEachListedWithTheirProvenance() => ReferenceManifest.AssertComplete(Operations);

    [Theory]
    [MemberData(nameof(References))]
    public void Each_matches_numpys_within_a_step(string reference, string photo)
    {
        using var image = PngDecoder.Decode(File.ReadAllBytes(Path.Combine(Photographs, photo)));
        using var expected = PngDecoder.Decode(File.ReadAllBytes(Path.Combine(Operations, reference + ".png")));

        Apply(image, reference);

        var tolerance = reference.StartsWith("threshold", StringComparison.Ordinal) ? 0 : 1;
        var worst = 0;
        for (var i = 0; i < image.Pixels.Length; i++)
            worst = Math.Max(worst, Math.Abs(image.Pixels[i] - expected.Pixels[i]));
        worst.Should().BeLessThanOrEqualTo(tolerance, reference);
    }

    [Theory]
    [InlineData("gamma-2.2")]
    [InlineData("levels-30-220-1.3-10-240")]
    [InlineData("curves-peak")]
    [InlineData("threshold-90")]
    public void Sixteen_bit_and_float_pixels_give_the_eight_bit_result(string reference)
    {
        using var eight = PngDecoder.Decode(File.ReadAllBytes(Path.Combine(Photographs, "chelsea.png")));
        using var sixteen = new PixelBuffer(eight.Width, eight.Height, PixelFormat.Rgba16);
        using var single = new PixelBuffer(eight.Width, eight.Height, PixelFormat.RgbaFloat);
        var words = MemoryMarshal.Cast<byte, ushort>(sixteen.Pixels);
        var floats = MemoryMarshal.Cast<byte, float>(single.Pixels);
        for (var i = 0; i < eight.Pixels.Length; i++)
        {
            words[i] = (ushort)(eight.Pixels[i] * 257);
            floats[i] = eight.Pixels[i] / 255f;
        }

        Apply(eight, reference);
        Apply(sixteen, reference);
        Apply(single, reference);

        for (var i = 0; i < eight.Pixels.Length; i++)
        {
            Math.Abs(words[i] / 257f - eight.Pixels[i]).Should().BeLessThanOrEqualTo(1f, $"16-bit {reference} at byte {i}");
            Math.Abs(floats[i] * 255f - eight.Pixels[i]).Should().BeLessThanOrEqualTo(1f, $"float {reference} at byte {i}");
        }
    }

    [Fact]
    public void A_curve_passes_through_its_points_and_holds_its_ends_outside_them()
    {
        using var ramp = new PixelBuffer(256, 1);
        for (var x = 0; x < 256; x++)
            new[] { (byte)x, (byte)x, (byte)x, (byte)255 }.CopyTo(ramp.Pixels.Slice(x * 4, 4));
        (byte, byte)[] points = [(20, 0), (128, 200), (230, 100)];

        PointAdjustments.Curves(ramp, points);

        foreach (var (input, output) in points)
            ramp.Pixels[input * 4].Should().Be(output);
        for (var x = 0; x < 20; x++)
            ramp.Pixels[x * 4].Should().Be(0, "before the first point the curve holds its first output");
        for (var x = 231; x < 256; x++)
            ramp.Pixels[x * 4].Should().Be(100, "after the last point the curve holds its last output");
        for (var x = 21; x < 128; x++)
            ramp.Pixels[x * 4].Should().BeGreaterThanOrEqualTo(ramp.Pixels[(x - 1) * 4], "monotone where its points rise");
    }

    [Fact]
    public void An_argument_outside_its_range_is_refused()
    {
        using var image = new PixelBuffer(1, 1);

        Assert.Throws<ArgumentOutOfRangeException>(() => PointAdjustments.Gamma(image, 0f));
        Assert.Throws<ArgumentOutOfRangeException>(() => PointAdjustments.Gamma(image, float.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => PointAdjustments.Levels(image, 200, 100));
        Assert.Throws<ArgumentOutOfRangeException>(() => PointAdjustments.Levels(image, 0, 255, -1f));
        Assert.Throws<ArgumentException>(() => PointAdjustments.Curves(image, [(0, 0)]));
        Assert.Throws<ArgumentException>(() => PointAdjustments.Curves(image, [(0, 0), (100, 50), (100, 60)]));
    }

    private static void Apply(PixelBuffer image, string reference)
    {
        var parts = reference.Split('-');
        switch (parts[0])
        {
            case "gamma":
                PointAdjustments.Gamma(image, Number(parts[1]));
                break;
            case "levels" when parts.Length == 3:
                PointAdjustments.Levels(image, byte.Parse(parts[1], CultureInfo.InvariantCulture), byte.Parse(parts[2], CultureInfo.InvariantCulture));
                break;
            case "levels":
                PointAdjustments.Levels(image, byte.Parse(parts[1], CultureInfo.InvariantCulture), byte.Parse(parts[2], CultureInfo.InvariantCulture),
                    Number(parts[3]), byte.Parse(parts[4], CultureInfo.InvariantCulture), byte.Parse(parts[5], CultureInfo.InvariantCulture));
                break;
            case "curves":
                PointAdjustments.Curves(image, parts[1] switch
                {
                    "s" => [(0, 0), (64, 40), (128, 128), (192, 215), (255, 255)],
                    "inverse" => [(0, 255), (255, 0)],
                    _ => [(20, 0), (128, 200), (230, 100)],
                });
                break;
            default:
                PointAdjustments.Threshold(image, byte.Parse(parts[1], CultureInfo.InvariantCulture));
                break;
        }
    }

    private static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);
}
