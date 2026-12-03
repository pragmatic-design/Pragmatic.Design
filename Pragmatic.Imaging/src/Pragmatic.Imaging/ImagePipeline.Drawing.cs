using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Drawing;

namespace Pragmatic.Imaging;

public sealed partial class ImagePipeline
{
    /// <summary>
    /// Fill <paramref name="path"/> with <paramref name="colour"/>, anti-aliased by the exact area each pixel has inside the
    /// path, in source-over: the colour's alpha times that coverage says how much of it shows. Curves are drawn within
    /// <see cref="ImageDrawing.CurveTolerance"/> of a pixel; what falls outside the image is dropped.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="rule"/> is not a fill rule.</exception>
    public ImagePipeline Fill(VectorPath path, Rgba colour, FillRule rule = FillRule.NonZero)
    {
        ArgumentNullException.ThrowIfNull(path);
        ThrowIfDisposed();
        ImageDrawing.Fill(_image, path, colour, rule);
        return this;
    }

    /// <summary>
    /// Stroke <paramref name="path"/> with <paramref name="colour"/> as <paramref name="style"/> says: its width in pixels
    /// centred on the path, its joins and caps, and its dashes. Anti-aliased by exact area, as <see cref="Fill"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when a value of <paramref name="style"/> is out of its range.</exception>
    public ImagePipeline Stroke(VectorPath path, Rgba colour, StrokeStyle style)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(style);
        ThrowIfDisposed();
        ImageDrawing.Stroke(_image, path, colour, style);
        return this;
    }
}
