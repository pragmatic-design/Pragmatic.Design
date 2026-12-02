using Pragmatic.Imaging.Codecs.Jpeg;
using Pragmatic.Imaging.Codecs.Metadata;
using Pragmatic.Imaging.Codecs.Transforms;
using Xunit;

namespace Pragmatic.Imaging.Codecs.Tests;

/// <summary>
///     A resize with a symmetric kernel centred on the source commutes with a mirror and a rotation (#1086). Halving a side of odd length
///     in pairs gives one pixel more than half of it, the last covering a pixel past the edge: a kernel that took the reduced image's
///     width for the source's moved the content by up to half a source pixel on every halving, and a mirror of the image was halved from
///     other pairs, which no kernel undoes (14 levels on this photograph with the geometry alone, 38 before). The image is a photograph with
///     both sides odd, so that a halving of either side meets the case.
/// </summary>
public class AResizeCommutesWithAMirrorTests
{
    private static readonly string Directory = Path.Combine(AppContext.BaseDirectory, "References", "Jpeg");

    // 203 × 151 reaches 80 × 60 through one halving of odd sides, and 40 × 30 through that one and a second, of 102 × 76.
    [Theory]
    [InlineData(80, 60)]
    [InlineData(40, 30)]
    public void Resizing_a_mirror_is_the_mirror_of_the_resize(int width, int height)
    {
        using var image = OddPhotograph();
        using var resized = Resampler.Resize(image, width, height);

        using var mirrored = Copy(image);
        PixelGeometry.FlipHorizontal(mirrored);
        using var resizedMirror = Resampler.Resize(mirrored, width, height);
        using var mirroredResize = Copy(resized);
        PixelGeometry.FlipHorizontal(mirroredResize);
        AssertWithinOneLevel(mirroredResize, resizedMirror, "horizontal mirror");

        using var flipped = Copy(image);
        PixelGeometry.FlipVertical(flipped);
        using var resizedFlip = Resampler.Resize(flipped, width, height);
        using var flippedResize = Copy(resized);
        PixelGeometry.FlipVertical(flippedResize);
        AssertWithinOneLevel(flippedResize, resizedFlip, "vertical mirror");

        using var rotated = PixelGeometry.Rotate180(image);
        using var resizedRotation = Resampler.Resize(rotated, width, height);
        using var rotatedResize = PixelGeometry.Rotate180(resized);
        AssertWithinOneLevel(rotatedResize, resizedRotation, "half turn");
    }

    // A JPEG decoded at a quarter is 51 × 38, a pixel in four of the 203 × 151 stored image, the last column past its edge. The thumbnail
    // that orients before it resizes places the oriented pixels with the oriented geometry; it must be the one that resizes first.
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void A_reduced_decode_resized_then_oriented_is_the_oriented_decode_resized(int orientation)
    {
        using var reduced = JpegDecoder.Decode(File.ReadAllBytes(Path.Combine(Directory, "chelsea-420.jpg")), JpegScale.Quarter);
        Assert.Equal((51, 38), (reduced.Width, reduced.Height));
        var geometry = (AxisGeometry.Reduced(203, 4), AxisGeometry.Reduced(151, 4));
        var (width, height) = ExifOrientation.SwapsAxes(orientation) ? (15, 20) : (20, 15);

        using var resized = Resampler.Resize(reduced, geometry, 20, 15);
        using var resizedThenOriented = ExifOrientation.Apply(Copy(resized), orientation);
        using var oriented = ExifOrientation.Apply(Copy(reduced), orientation);
        using var orientedThenResized = Resampler.Resize(oriented, ExifOrientation.Apply(geometry, 51, 38, orientation), width, height);

        AssertWithinOneLevel(resizedThenOriented, orientedThenResized, $"orientation {orientation}");
    }

    // 203 × 151: both sides odd.
    private static PixelBuffer OddPhotograph() => JpegDecoder.Decode(File.ReadAllBytes(Path.Combine(Directory, "chelsea-420.jpg")));

    private static PixelBuffer Copy(PixelBuffer image) => PixelGeometry.Crop(image, 0, 0, image.Width, image.Height);

    private static void AssertWithinOneLevel(PixelBuffer expected, PixelBuffer actual, string transform)
    {
        Assert.Equal((expected.Width, expected.Height), (actual.Width, actual.Height));
        var largest = 0;
        var inner = 0;
        var where = (0, 0);
        for (var y = 0; y < expected.Height; y++)
        {
            var e = expected.Row(y);
            var a = actual.Row(y);
            for (var i = 0; i < e.Length; i++)
            {
                var d = Math.Abs(e[i] - a[i]);
                if (d > largest) (largest, where) = (d, (i / 4, y));
                if (y > 1 && y < expected.Height - 2 && i / 4 > 1 && i / 4 < expected.Width - 2)
                    inner = Math.Max(inner, d);
            }
        }

        Assert.True(largest <= 1, $"{transform}: the largest difference is {largest} levels at {where}, {inner} two pixels from the edges.");
    }
}
