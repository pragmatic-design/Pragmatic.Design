using Pragmatic.Imaging.Codecs.Transforms;

namespace Pragmatic.Imaging;

public sealed partial class ImagePipeline
{
    /// <summary>
    /// Draw <paramref name="overlay"/>'s current image over this one, its top-left corner at (<paramref name="x"/>,
    /// <paramref name="y"/>), which may lie partly or wholly outside. Its alpha times <paramref name="opacity"/> says how much
    /// of the <paramref name="mode"/> blend shows. The overlay's pixels are taken as they are, in whatever colour space each
    /// pipeline holds; the overlay is left unchanged.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="opacity"/> is outside 0..1, or <paramref name="mode"/> is not a blend mode.</exception>
    public ImagePipeline Composite(ImagePipeline overlay, int x, int y, float opacity = 1f, BlendMode mode = BlendMode.Normal)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        ThrowIfDisposed();
        overlay.ThrowIfDisposed();
        ImageComposition.Composite(_image, overlay._image, x, y, opacity, mode);
        return this;
    }

    /// <summary>
    /// Multiply each pixel's alpha by <paramref name="mask"/>'s value there, its Rec. 709 luma times its own alpha: white
    /// keeps a pixel, black and transparency remove it. The two must be the same size.
    /// </summary>
    /// <exception cref="ArgumentException">Thrown when the two differ in size, or this image's format has no alpha.</exception>
    public ImagePipeline Mask(ImagePipeline mask)
    {
        ArgumentNullException.ThrowIfNull(mask);
        ThrowIfDisposed();
        mask.ThrowIfDisposed();
        ImageComposition.Mask(_image, mask._image);
        return this;
    }

    /// <summary>
    /// Draw <paramref name="mark"/>'s current image at <paramref name="opacity"/>: anchored <paramref name="margin"/> pixels in
    /// from the edges of <paramref name="position"/> (centred on an axis it does not name), or tiled from the top-left corner
    /// with the margin before the first copy and between each.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown for an opacity outside 0..1, or a position that is not one of the values.</exception>
    public ImagePipeline Watermark(ImagePipeline mark, WatermarkPosition position, uint margin = 0, float opacity = 1f)
    {
        ArgumentNullException.ThrowIfNull(mark);
        ThrowIfDisposed();
        mark.ThrowIfDisposed();
        ImageComposition.Watermark(_image, mark._image, position, Dimension(margin), opacity);
        return this;
    }
}
