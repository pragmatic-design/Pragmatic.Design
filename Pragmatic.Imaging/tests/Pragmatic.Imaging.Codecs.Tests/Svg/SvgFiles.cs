using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Imaging.Codecs.Svg;
using Pragmatic.Testing.Assertions;
using Pragmatic.Testing.Visual;

namespace Pragmatic.Imaging.Codecs.Tests.Svg;

/// <summary>
///     The tests of resvg's test suite in <c>References/Svg</c>, each an SVG file and the PNG the suite holds renderers to,
///     with their provenance in the directory's manifest; which were left out, and why, is <c>svg</c> in
///     <c>scripts/visual-references.py</c>.
/// </summary>
internal static class SvgFiles
{
    public static readonly string Directory = Path.Combine(AppContext.BaseDirectory, "References", "Svg");

    /// <summary>The tests of one of the suite's directories, <c>shapes</c>, <c>structure</c> or <c>painting</c>, by file name.</summary>
    public static TheoryData<string> Of(string category)
    {
        var names = new TheoryData<string>();
        foreach (var path in System.IO.Directory.EnumerateFiles(Directory, category + ".*.svg").Order(StringComparer.Ordinal))
            names.Add(Path.GetFileName(path));
        return names;
    }

    /// <summary>
    ///     The test drawn at half its reference's size, against the reference halved, each pixel the mean of the four it
    ///     covers, both laid over white, held to <paramref name="thresholds" />.
    /// </summary>
    /// <remarks>
    ///     Half the size is a quarter of the SSIM's work, which at the references' 500 x 500 is most of a test's time, and the
    ///     comparison is no looser for it: measured on the whole of the three directories, 452 tests reached 0.99 at half the
    ///     size and 464 at the full size, and no test copied here fell below it at either.
    /// </remarks>
    public static void AssertDrawsAsItsReference(string name, VisualThresholds thresholds)
    {
        var file = Read(name);
        SvgDecoder.IsSvg(file).Should().BeTrue();
        var expected = Halved(Reference(name));

        using var image = SvgDecoder.Decode(file, expected.Width, expected.Height);

        VisualComparison.AssertSimilar(OverWhite(image), expected, thresholds, name);
    }

    public static byte[] Read(string name) => File.ReadAllBytes(Path.Combine(Directory, name));

    /// <summary>The reference image, over white.</summary>
    public static RgbaImage Reference(string name)
    {
        using var image = PngDecoder.Decode(Read(Path.ChangeExtension(name, ".png")));
        return OverWhite(image);
    }

    // Each pixel the rounded mean of the 2 x 2 it covers; a last odd row or column is dropped.
    private static RgbaImage Halved(RgbaImage image)
    {
        var width = image.Width / 2;
        var height = image.Height / 2;
        var source = image.Pixels;
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var top = (2 * y * image.Width + 2 * x) * 4;
                var bottom = top + image.Width * 4;
                for (var c = 0; c < 4; c++)
                    pixels[(y * width + x) * 4 + c] = (byte)((source[top + c] + source[top + 4 + c] + source[bottom + c] + source[bottom + 4 + c] + 2) / 4);
            }
        }

        return new RgbaImage(width, height, pixels);
    }

    /// <summary>
    ///     The pixels laid over white: the references are transparent where nothing is drawn, and a colour under alpha zero
    ///     is no part of what is seen.
    /// </summary>
    public static RgbaImage OverWhite(PixelBuffer image)
    {
        var rgba = image.Format == PixelFormat.Rgba8 ? image : null;
        using var converted = rgba is null ? PixelConversion.ToRgba8(image) : null;
        var source = (rgba ?? converted!).Pixels;
        var pixels = new byte[source.Length];
        for (var i = 0; i < source.Length; i += 4)
        {
            var alpha = source[i + 3];
            for (var c = 0; c < 3; c++)
                pixels[i + c] = (byte)((source[i + c] * alpha + 255 * (255 - alpha) + 127) / 255);
            pixels[i + 3] = 255;
        }

        return new RgbaImage(image.Width, image.Height, pixels);
    }
}
