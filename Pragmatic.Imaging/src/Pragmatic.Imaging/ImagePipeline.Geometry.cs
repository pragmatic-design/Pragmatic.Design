using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Transforms;

namespace Pragmatic.Imaging;

public sealed partial class ImagePipeline
{
    /// <summary>Rotate the image clockwise. Only 90, 180, and 270 degrees are supported.</summary>
    /// <exception cref="ArgumentException">Thrown when <paramref name="degrees"/> is not 90, 180, or 270.</exception>
    public ImagePipeline Rotate(int degrees)
    {
        ThrowIfDisposed();
        Replace(degrees switch
        {
            90 => PixelGeometry.Rotate90(_image),
            180 => PixelGeometry.Rotate180(_image),
            270 => PixelGeometry.Rotate270(_image),
            _ => throw new ArgumentException("Only 90, 180, and 270 degrees are supported.", nameof(degrees)),
        });
        return this;
    }

    /// <summary>
    /// Rotate clockwise by any angle about the centre, sampling bilinearly. With <paramref name="expand"/> the canvas grows to
    /// hold the whole image; without, it keeps its size. What the image does not cover is <paramref name="background"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="degrees"/> is NaN or infinite.</exception>
    public ImagePipeline Rotate(float degrees, Rgba background, bool expand = true)
    {
        ThrowIfDisposed();
        Replace(ImageGeometry.Rotate(_image, degrees, background, expand));
        return this;
    }

    /// <summary>
    /// An affine transform onto a canvas: the pixel (x, y) lands at (m11·x + m12·y + m13, m21·x + m22·y + m23), pixel centres
    /// at integer coordinates.
    /// </summary>
    /// <exception cref="ArgumentException">Thrown for a matrix that is not six finite numbers or cannot be inverted.</exception>
    public ImagePipeline Affine(ReadOnlySpan<double> matrix, uint width, uint height, Rgba background)
    {
        ThrowIfDisposed();
        Replace(ImageGeometry.Affine(_image, matrix, Dimension(width), Dimension(height), background));
        return this;
    }

    /// <summary>
    /// A perspective transform moving the corners (top-left, top-right, bottom-right, bottom-left) to the points given, on a
    /// canvas of the image's size.
    /// </summary>
    /// <exception cref="ArgumentException">Thrown for anything but four corners that make a quadrilateral.</exception>
    public ImagePipeline Perspective(ReadOnlySpan<(double X, double Y)> corners, Rgba background)
    {
        ThrowIfDisposed();
        Replace(ImageGeometry.Perspective(_image, corners, background));
        return this;
    }

    /// <summary>Extend the canvas by the margins given, filled with <paramref name="colour"/>.</summary>
    public ImagePipeline Pad(uint left, uint top, uint right, uint bottom, Rgba colour)
    {
        ThrowIfDisposed();
        Replace(ImageGeometry.Pad(_image, (int)left, (int)top, (int)right, (int)bottom, colour));
        return this;
    }

    /// <summary>
    /// Cut the border of the top-left pixel's colour, within <paramref name="tolerance"/> 8-bit steps on every channel.
    /// </summary>
    public ImagePipeline Trim(byte tolerance = 0)
    {
        ThrowIfDisposed();
        Replace(ImageGeometry.Trim(_image, tolerance));
        return this;
    }
}
