using System.Runtime.InteropServices;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Imaging.Codecs.Transforms;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     The unsharp mask, a convolution, the median and Sobel's edges against SciPy's <c>ndimage</c> and scikit-image, edges
///     repeated (References/Operations, <c>scripts/visual-references.py operations</c>). Tolerances: one 8-bit step for Sobel,
///     whose square root rounds the other way where single and double precision differ; none for the rest. The convolution's
///     weights are quarters, exact in either precision; the median selects; the unsharp mask rounds its blur to bytes before
///     the difference, and on this photograph no blurred value lies near enough a rounding boundary to round differently.
/// </summary>
public class FiltersMatchSciPyTests
{
    private static readonly string Operations = Path.Combine(AppContext.BaseDirectory, "References", "Operations");
    private static readonly string Photographs = Path.Combine(AppContext.BaseDirectory, "References", "Photographs");

    [Fact]
    public void An_unsharp_mask_with_an_amount_matches()
    {
        using var source = Photo("chelsea.png");
        using var sharpened = GaussianBlur.Unsharpen(source, 1.5f, 2, 1.5f);

        AssertClose(sharpened, Reference("unsharp-1.5-1.5-2"), 0);
    }

    [Fact]
    public void A_convolution_matches_scipys_correlate()
    {
        using var source = Photo("coffee.png");
        float[] kernel =
        [
            0.25f, 0, 0, 0, -0.25f,
            0.5f, 0, 0, 0, -0.5f,
            0.25f, 0, 0.25f, 0, -0.25f,
        ];

        using var convolved = ImageFilters.Convolve(source, kernel, 5, 0.5f);

        AssertClose(convolved, Reference("convolve-5x3"), 0);
    }

    [Fact]
    public void The_median_matches_scipys_median_filter()
    {
        using var source = Reference("median-source");
        using var filtered = ImageFilters.Median(source, 2);

        AssertClose(filtered, Reference("median-5"), 0);
    }

    [Fact]
    public void The_pipeline_applies_the_median_it_is_asked_for()
    {
        using var pipeline = ImagePipeline.Load(File.ReadAllBytes(Path.Combine(Operations, "median-source.png")));

        using var filtered = PngDecoder.Decode(pipeline.Median(2).Encode(ImageFormat.Png));

        AssertClose(filtered, Reference("median-5"), 0);
    }

    [Fact]
    public void The_median_of_sixteen_bit_and_float_pixels_is_the_eight_bit_one()
    {
        using var eight = Reference("median-source");
        using var sixteen = new PixelBuffer(eight.Width, eight.Height, PixelFormat.Rgba16);
        using var single = new PixelBuffer(eight.Width, eight.Height, PixelFormat.RgbaFloat);
        var words = MemoryMarshal.Cast<byte, ushort>(sixteen.Pixels);
        var floats = MemoryMarshal.Cast<byte, float>(single.Pixels);
        for (var i = 0; i < eight.Pixels.Length; i++)
        {
            words[i] = (ushort)(eight.Pixels[i] * 257);
            floats[i] = eight.Pixels[i] / 255f;
        }

        using var expected = ImageFilters.Median(eight, 2);
        using var deep = ImageFilters.Median(sixteen, 2);
        using var precise = ImageFilters.Median(single, 2);

        var deepWords = MemoryMarshal.Cast<byte, ushort>(deep.Pixels);
        var preciseFloats = MemoryMarshal.Cast<byte, float>(precise.Pixels);
        for (var i = 0; i < expected.Pixels.Length; i++)
        {
            deepWords[i].Should().Be((ushort)(expected.Pixels[i] * 257), $"16-bit median at sample {i}");
            preciseFloats[i].Should().Be(expected.Pixels[i] / 255f, $"float median at sample {i}");
        }
    }

    [Fact]
    public void Sobel_matches_scikit_image()
    {
        using var source = Reference("sobel-source");
        using var edges = ImageFilters.Sobel(source);

        AssertClose(edges, Reference("sobel"), 1);
    }

    [Fact]
    public void An_argument_outside_its_range_is_refused()
    {
        using var image = new PixelBuffer(4, 4);

        Assert.Throws<ArgumentException>(() => ImageFilters.Convolve(image, [1, 1], 2));
        Assert.Throws<ArgumentException>(() => ImageFilters.Convolve(image, [1, 1, 1, 1, 1, 1], 3));
        Assert.Throws<ArgumentException>(() => ImageFilters.Convolve(image, [1, float.NaN, 1], 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageFilters.Convolve(image, [1], 1, float.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageFilters.Median(image, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => GaussianBlur.Unsharpen(image, 1f, 1, -1f));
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
