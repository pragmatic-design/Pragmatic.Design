namespace Pragmatic.Imaging.Codecs.Avif;

/// <summary>
///     A <c>clap</c> property (ISO/IEC 14496-12, 12.1.4): the clean aperture's width and height and its centre's offset
///     from the image's centre, each a fraction. MIAF (ISO/IEC 23000-22, 7.3.6.7) asks the size and the top-left corner
///     to be whole pixels; libavif refuses a file whose aperture is not, and so does <see cref="Crop" />.
/// </summary>
internal sealed record AvifCleanAperture(
    int WidthN, int WidthD, int HeightN, int HeightD, int HorizontalOffsetN, int HorizontalOffsetD, int VerticalOffsetN,
    int VerticalOffsetD)
{
    /// <summary>The region of a <paramref name="width" /> by <paramref name="height" /> image the aperture keeps, as libavif's avifCropRectFromCleanApertureBox computes it.</summary>
    public (int X, int Y, int Width, int Height) Crop(int width, int height)
    {
        if (WidthD <= 0 || HeightD <= 0 || HorizontalOffsetD <= 0 || VerticalOffsetD <= 0)
            throw Invalid("a denominator is not positive");
        if (WidthN < 0 || HeightN < 0)
            throw Invalid("the width or height is negative");
        if (WidthN % WidthD != 0 || HeightN % HeightD != 0)
            throw Invalid("the width or height is not a whole number of pixels");
        var apertureWidth = WidthN / WidthD;
        var apertureHeight = HeightN / HeightD;
        var x = Corner(width, HorizontalOffsetN, HorizontalOffsetD, apertureWidth);
        var y = Corner(height, VerticalOffsetN, VerticalOffsetD, apertureHeight);
        if (apertureWidth == 0 || apertureHeight == 0 || x + apertureWidth > width || y + apertureHeight > height)
            throw Invalid($"the region ({x}, {y}, {apertureWidth}, {apertureHeight}) is not inside the {width} x {height} image");
        return ((int)x, (int)y, apertureWidth, apertureHeight);
    }

    // size / 2 + offset - aperture / 2, over the common denominator 2 * offsetD, which must divide it.
    private static long Corner(int size, int offsetN, int offsetD, int aperture)
    {
        var numerator = (long)size * offsetD + 2L * offsetN - (long)aperture * offsetD;
        var denominator = 2L * offsetD;
        if (numerator % denominator != 0)
            throw Invalid("the top-left corner is not a whole pixel");
        if (numerator < 0)
            throw Invalid("the top-left corner is outside the image");
        return numerator / denominator;
    }

    private static ImageDecodeException Invalid(string why) => new($"AVIF: the clean aperture (clap) is invalid: {why}.");
}
