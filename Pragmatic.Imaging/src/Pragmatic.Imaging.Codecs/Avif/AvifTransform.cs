using Pragmatic.Imaging.Codecs.Transforms;

namespace Pragmatic.Imaging.Codecs.Avif;

/// <summary>
///     The transformative properties of the primary image, applied in the order MIAF (ISO/IEC 23000-22, 7.3.6.7) gives
///     and libavif follows: the clean aperture, then the rotation, then the mirror.
/// </summary>
/// <param name="CleanAperture">The <c>clap</c> property, or null.</param>
/// <param name="Rotation">The <c>irot</c> angle, in quarter turns anti-clockwise: 0 to 3.</param>
/// <param name="MirrorAxis">The <c>imir</c> axis, 0 horizontal (top and bottom swap) or 1 vertical (left and right swap), or null.</param>
internal sealed record AvifTransform(AvifCleanAperture? CleanAperture, int Rotation, int? MirrorAxis)
{
    public static AvifTransform None { get; } = new(null, 0, null);

    /// <summary>
    ///     <paramref name="image" /> transformed: the same buffer when there is nothing to do or only a mirror, else a new
    ///     one, and <paramref name="image" /> disposed.
    /// </summary>
    public PixelBuffer Apply(PixelBuffer image)
    {
        if (CleanAperture is not null)
        {
            var (x, y, width, height) = CleanAperture.Crop(image.Width, image.Height);
            if (x != 0 || y != 0 || width != image.Width || height != image.Height)
                image = Replace(image, PixelGeometry.Crop(image, x, y, width, height));
        }

        image = Rotation switch
        {
            1 => Replace(image, PixelGeometry.Rotate270(image)),
            2 => Replace(image, PixelGeometry.Rotate180(image)),
            3 => Replace(image, PixelGeometry.Rotate90(image)),
            _ => image,
        };
        if (MirrorAxis == 0)
            PixelGeometry.FlipVertical(image);
        else if (MirrorAxis == 1)
            PixelGeometry.FlipHorizontal(image);
        return image;
    }

    private static PixelBuffer Replace(PixelBuffer old, PixelBuffer result)
    {
        old.Dispose();
        return result;
    }
}
