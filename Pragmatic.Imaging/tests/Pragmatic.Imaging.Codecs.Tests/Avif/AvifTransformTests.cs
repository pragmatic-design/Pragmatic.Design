using Pragmatic.Imaging.Codecs.Avif;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Avif;

/// <summary>
///     The clean aperture, rotation and mirror an AVIF file declares, which no reference beside the AV1 ones carries but a
///     rotation: the region libavif's avifCropRectFromCleanApertureBox keeps, and the order MIAF gives.
/// </summary>
public class AvifTransformTests
{
    [Theory]
    // Centred: (10 - 4) / 2 on each side.
    [InlineData(10, 8, 4, 1, 2, 1, 0, 1, 0, 1, 3, 3, 4, 2)]
    // An offset of 1 right and 1/2 up, on an odd height: x = 10/2 + 1 - 4/2 = 4, y = 9/2 - 1/2 - 4/2 = 2.
    [InlineData(10, 9, 4, 1, 4, 1, 1, 1, -1, 2, 4, 2, 4, 4)]
    // Fractions with a common factor: 8/2 wide.
    [InlineData(10, 10, 8, 2, 10, 1, 0, 1, 0, 1, 3, 0, 4, 10)]
    public void The_clean_aperture_keeps_libavifs_region(
        int width, int height, int widthN, int widthD, int heightN, int heightD, int horizontalN, int horizontalD,
        int verticalN, int verticalD, int x, int y, int cropWidth, int cropHeight)
    {
        var aperture = new AvifCleanAperture(widthN, widthD, heightN, heightD, horizontalN, horizontalD, verticalN, verticalD);

        aperture.Crop(width, height).Should().Be((x, y, cropWidth, cropHeight));
    }

    [Theory]
    // A denominator of zero.
    [InlineData(4, 0, 4, 1, 0, 1, 0, 1)]
    // A width that is not a whole number of pixels.
    [InlineData(7, 2, 4, 1, 0, 1, 0, 1)]
    // A corner half a pixel in: (10 - 5) / 2.
    [InlineData(5, 1, 4, 1, 0, 1, 0, 1)]
    // A corner left of the image.
    [InlineData(4, 1, 4, 1, -4, 1, 0, 1)]
    // A region past the right edge.
    [InlineData(4, 1, 4, 1, 4, 1, 0, 1)]
    // No pixels at all.
    [InlineData(0, 1, 4, 1, 0, 1, 0, 1)]
    public void An_invalid_clean_aperture_is_refused(
        int widthN, int widthD, int heightN, int heightD, int horizontalN, int horizontalD, int verticalN, int verticalD)
    {
        var aperture = new AvifCleanAperture(widthN, widthD, heightN, heightD, horizontalN, horizontalD, verticalN, verticalD);

        var crop = () => aperture.Crop(10, 8);

        crop.Should().Throw<ImageDecodeException>();
    }

    [Fact]
    public void A_quarter_turn_anti_clockwise_moves_the_right_column_to_the_top_row()
    {
        // 3 x 2, each pixel's red its index: 0 1 2 / 3 4 5. Anti-clockwise, libavif's angle 1: 2 5 / 1 4 / 0 3.
        var result = new AvifTransform(null, 1, null).Apply(Numbered(3, 2));

        Reds(result).Should().Equal(2, 5, 1, 4, 0, 3);
    }

    [Fact]
    public void A_quarter_turn_clockwise_moves_the_left_column_to_the_top_row()
    {
        // libavif's angle 3: 3 0 / 4 1 / 5 2.
        var result = new AvifTransform(null, 3, null).Apply(Numbered(3, 2));

        Reds(result).Should().Equal(3, 0, 4, 1, 5, 2);
    }

    [Theory]
    // Axis 0, the horizontal axis: top and bottom swap.
    [InlineData(0, new[] { 3, 4, 5, 0, 1, 2 })]
    // Axis 1, the vertical axis: left and right swap.
    [InlineData(1, new[] { 2, 1, 0, 5, 4, 3 })]
    public void A_mirror_swaps_across_its_axis(int axis, int[] expected)
    {
        var result = new AvifTransform(null, 0, axis).Apply(Numbered(3, 2));

        Reds(result).Should().Equal(expected.Select(e => (byte)e));
    }

    [Fact]
    public void The_aperture_comes_before_the_rotation_and_the_rotation_before_the_mirror()
    {
        // 4 x 2: 0 1 2 3 / 4 5 6 7. The aperture, 2 x 2 one pixel left of centre, keeps 0 1 / 4 5; a quarter turn
        // anti-clockwise gives 1 5 / 0 4; a mirror across the vertical axis 5 1 / 4 0. Mirroring before turning gives
        // 0 4 / 1 5, and turning before cropping puts the aperture outside the turned 2 x 4 image.
        var aperture = new AvifCleanAperture(2, 1, 2, 1, -1, 1, 0, 1);

        var result = new AvifTransform(aperture, 1, 1).Apply(Numbered(4, 2));

        (result.Width, result.Height).Should().Be((2, 2));
        Reds(result).Should().Equal(5, 1, 4, 0);
    }

    private static PixelBuffer Numbered(int width, int height)
    {
        var image = new PixelBuffer(width, height);
        for (var i = 0; i < width * height; i++)
            image.Pixels[i * 4] = (byte)i;
        return image;
    }

    private static byte[] Reds(PixelBuffer image)
    {
        using (image)
            return [.. Enumerable.Range(0, image.Width * image.Height).Select(i => image.Pixels[i * 4])];
    }
}
