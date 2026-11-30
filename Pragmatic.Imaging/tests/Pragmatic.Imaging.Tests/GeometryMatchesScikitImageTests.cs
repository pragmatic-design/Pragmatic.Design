using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Imaging.Codecs.Transforms;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     Rotation by any angle, affine and perspective transforms against scikit-image's <c>warp</c> (bilinear, a constant
///     background), and padding and trimming against Pillow (References/Operations, <c>scripts/visual-references.py
///     operations</c>). Tolerance: one 8-bit step for the transforms, which sum in single precision where scikit-image sums in
///     double; none for padding and trimming, which copy. Then a transparent background that does not darken an edge, and
///     arguments refused.
/// </summary>
public class GeometryMatchesScikitImageTests
{
    private static readonly string Operations = Path.Combine(AppContext.BaseDirectory, "References", "Operations");
    private static readonly string Photographs = Path.Combine(AppContext.BaseDirectory, "References", "Photographs");

    [Fact]
    public void A_rotation_that_expands_the_canvas_matches()
    {
        using var source = Photo("astronaut.png");
        using var rotated = ImageGeometry.Rotate(source, 30f, Rgba.White);

        AssertClose(rotated, Reference("rotate-30-expand"), 1);
    }

    [Fact]
    public void A_rotation_that_keeps_the_canvas_matches()
    {
        using var source = Photo("coffee.png");
        using var rotated = ImageGeometry.Rotate(source, 17.5f, Rgba.Black, expand: false);

        AssertClose(rotated, Reference("rotate-17.5-crop"), 1);
    }

    [Fact]
    public void An_affine_transform_matches()
    {
        using var source = Photo("chelsea.png");
        using var warped = ImageGeometry.Affine(source, [0.8, 0.2, 10, -0.1, 0.9, 20], 400, 300, new Rgba(128, 128, 128));

        AssertClose(warped, Reference("affine"), 1);
    }

    [Fact]
    public void A_perspective_transform_matches()
    {
        using var source = Photo("rocket.png");
        double w = source.Width - 1, h = source.Height - 1;

        using var warped = ImageGeometry.Perspective(source, [(30, 10), (w - 20, 40), (w - 50, h - 10), (10, h - 30)], Rgba.Black);

        AssertClose(warped, Reference("perspective"), 1);
    }

    [Fact]
    public void Padding_matches_pillows_expand()
    {
        using var source = Reference("pad-source");
        using var padded = ImageGeometry.Pad(source, 12, 7, 20, 3, new Rgba(255, 0, 255));

        AssertClose(padded, Reference("pad"), 0);
    }

    [Theory]
    [InlineData("pad", 0, "trim")]
    [InlineData("pad-noisy", 3, "trim-noisy-3")]
    public void Trimming_matches_pillows_bounding_box(string input, byte tolerance, string expected)
    {
        using var source = Reference(input);
        using var trimmed = ImageGeometry.Trim(source, tolerance);

        AssertClose(trimmed, Reference(expected), 0);
    }

    [Fact]
    public void A_transparent_background_does_not_darken_the_edge()
    {
        using var red = new PixelBuffer(40, 40);
        for (var i = 0; i < red.Pixels.Length; i += 4)
            new byte[] { 220, 30, 30, 255 }.CopyTo(red.Pixels.Slice(i, 4));

        using var rotated = ImageGeometry.Rotate(red, 20f, Rgba.Transparent);

        var partial = 0;
        for (var i = 0; i < rotated.Pixels.Length; i += 4)
        {
            var alpha = rotated.Pixels[i + 3];
            if (alpha is 0 or 255)
                continue;
            partial++;
            // Straight interpolation would mix in the background's black: an edge at alpha 128 would come out near 110.
            rotated.Pixels[i].Should().BeGreaterThanOrEqualTo((byte)218, $"red at an edge pixel of alpha {alpha}");
        }

        partial.Should().BeGreaterThan(0, "a rotation by 20 degrees leaves partly covered edge pixels");
    }

    [Fact]
    public void An_argument_outside_its_range_is_refused()
    {
        using var image = new PixelBuffer(4, 4);

        Assert.Throws<ArgumentOutOfRangeException>(() => ImageGeometry.Rotate(image, float.NaN, Rgba.Black));
        Assert.Throws<ArgumentException>(() => ImageGeometry.Affine(image, [1, 0, 0, 0, 1], 4, 4, Rgba.Black));
        Assert.Throws<ArgumentException>(() => ImageGeometry.Affine(image, [1, 2, 0, 2, 4, 0], 4, 4, Rgba.Black));
        Assert.Throws<ArgumentException>(() => ImageGeometry.Perspective(image, [(0, 0), (1, 1), (2, 2), (3, 3)], Rgba.Black));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageGeometry.Pad(image, -1, 0, 0, 0, Rgba.Black));
    }

    private static void AssertClose(PixelBuffer actual, PixelBuffer expected, int tolerance)
    {
        using (expected)
        {
            (actual.Width, actual.Height).Should().Be((expected.Width, expected.Height));
            actual.Format.Should().Be(expected.Format);
            var worst = 0;
            for (var i = 0; i < actual.Pixels.Length; i++)
                worst = Math.Max(worst, Math.Abs(actual.Pixels[i] - expected.Pixels[i]));
            worst.Should().BeLessThanOrEqualTo(tolerance);
        }
    }

    private static PixelBuffer Photo(string name) => PngDecoder.Decode(File.ReadAllBytes(Path.Combine(Photographs, name)));

    private static PixelBuffer Reference(string name) => PngDecoder.Decode(File.ReadAllBytes(Path.Combine(Operations, name + ".png")));
}
