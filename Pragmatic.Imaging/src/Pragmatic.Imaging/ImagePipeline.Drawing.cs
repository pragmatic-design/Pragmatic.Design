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
}
