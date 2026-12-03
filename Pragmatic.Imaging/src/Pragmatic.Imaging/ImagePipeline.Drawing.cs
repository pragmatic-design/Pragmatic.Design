using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Imaging.Codecs.Transforms;

namespace Pragmatic.Imaging;

public sealed partial class ImagePipeline
{
    /// <summary>
    /// Fill <paramref name="path"/> with <paramref name="paint"/> (an <see cref="Rgba"/> is a solid paint), anti-aliased by
    /// the exact area each pixel has inside the path: the paint's alpha times that coverage, times
    /// <paramref name="opacity"/>, says how much of the <paramref name="mode"/> blend shows. Curves are drawn within
    /// <see cref="ImageDrawing.CurveTolerance"/> of a pixel; what falls outside the image is dropped. Through
    /// <paramref name="clip"/>, a mask the size of the current image, each pixel shows by the mask's coverage too.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the rule, the mode, the opacity or a value of the paint is out of its range.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="clip"/> is not the size of the current image.</exception>
    public ImagePipeline Fill(VectorPath path, Paint paint, FillRule rule = FillRule.NonZero, BlendMode mode = BlendMode.Normal, float opacity = 1f,
        ClipMask? clip = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(paint);
        ThrowIfDisposed();
        ImageDrawing.Fill(_image, path, paint, rule, mode, opacity, clip);
        return this;
    }

    /// <summary>
    /// Stroke <paramref name="path"/> with <paramref name="paint"/> as <paramref name="style"/> says: its width in pixels
    /// centred on the path, its joins and caps, and its dashes, painted as <see cref="Fill"/> paints.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when a value of <paramref name="style"/>, the mode, the opacity or a value of the paint is out of its range.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="clip"/> is not the size of the current image.</exception>
    public ImagePipeline Stroke(VectorPath path, Paint paint, StrokeStyle style, BlendMode mode = BlendMode.Normal, float opacity = 1f,
        ClipMask? clip = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(paint);
        ArgumentNullException.ThrowIfNull(style);
        ThrowIfDisposed();
        ImageDrawing.Stroke(_image, path, paint, style, mode, opacity, clip);
        return this;
    }

    /// <summary>
    /// Draw <paramref name="text"/> with its first baseline at (<paramref name="x"/>, <paramref name="y"/>), set as
    /// <paramref name="style"/> says (<see cref="Font.Default"/> is Noto Sans) and painted as <see cref="Fill"/> paints.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when a value of <paramref name="style"/>, the mode, the opacity or a value of the paint is out of its range.</exception>
    public ImagePipeline DrawText(string text, float x, float y, TextStyle style, Paint paint, BlendMode mode = BlendMode.Normal, float opacity = 1f,
        ClipMask? clip = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(paint);
        ThrowIfDisposed();
        ImageDrawing.DrawText(_image, text, x, y, style, paint, mode, opacity, clip);
        return this;
    }

    /// <summary>
    /// Draw <paramref name="text"/> as a watermark, as <see cref="Watermark"/> places an image one: anchored
    /// <paramref name="margin"/> pixels in from the edges of <paramref name="position"/>, or tiled, at <paramref name="opacity"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when a value of <paramref name="style"/>, the opacity, the position or a value of the paint is out of its range.</exception>
    public ImagePipeline WatermarkText(string text, TextStyle style, Paint paint, WatermarkPosition position, uint margin = 0, float opacity = 1f)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(paint);
        ThrowIfDisposed();
        ImageDrawing.WatermarkText(_image, text, style, paint, position, Dimension(margin), opacity);
        return this;
    }
}
