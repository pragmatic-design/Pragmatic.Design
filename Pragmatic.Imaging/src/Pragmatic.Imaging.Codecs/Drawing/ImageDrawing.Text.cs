using System.Buffers;
using Pragmatic.Imaging.Codecs.Transforms;

namespace Pragmatic.Imaging.Codecs.Drawing;

// Text: each glyph's outline covered by exact area as any shape is, once per size and quarter-pixel position, and kept by
// its font; past LargestMaskedText the glyphs are filled as one path, since a mask that large costs more to keep than to
// draw again.
public static partial class ImageDrawing
{
    // Pixels to the em past which text is filled as a path: a glyph's mask grows with the square of the size.
    private const float LargestMaskedText = 256f;

    /// <summary>
    ///     Draw <paramref name="text" /> with its first baseline at (<paramref name="x" />, <paramref name="y" />), each line
    ///     aligned against <paramref name="x" /> as <paramref name="style" /> says, painted as <see cref="Fill" /> paints.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown for a size or line spacing that is not a number greater than zero, an alignment that is not one of the values, or as <see cref="Fill" /> for the paint, mode and opacity.</exception>
    public static void DrawText(PixelBuffer image, string text, float x, float y, TextStyle style, Paint paint, BlendMode mode = BlendMode.Normal,
        float opacity = 1f, ClipMask? clip = null)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(text);
        Check(style);
        if (!float.IsFinite(x) || !float.IsFinite(y))
            throw new ArgumentOutOfRangeException(nameof(x), "Text is drawn at a point with finite coordinates.");
        if (!Paintable(image, paint, mode, opacity, clip))
            return;

        if (style.Size > LargestMaskedText)
        {
            var path = new VectorPath();
            TextLayout.Set(text, style, x, y, new PathGlyphs(style.Font, style.Size / style.Font.Parsed.UnitsPerEm, path));
            FillWithin(image, path, paint, FillRule.NonZero, CurveTolerance, mode, opacity, clip);
            return;
        }

        var window = new PixelRectangle(0, 0, image.Width, image.Height);
        if (clip is not null)
            window = window.Intersect(clip.Bounds);
        var below = ArrayPool<float>.Shared.Rent(image.Width * 4);
        var above = ArrayPool<float>.Shared.Rent(image.Width * 4);
        var coverage = ArrayPool<float>.Shared.Rent(image.Width);
        var sink = new PaintSink(image, paint, mode, opacity, clip, below, above);
        try
        {
            TextLayout.Set(text, style, x, y, new GlyphPainter(style.Font, style.Size, sink, window, coverage), hand: true);
        }
        finally
        {
            sink.Release();
            ArrayPool<float>.Shared.Return(below);
            ArrayPool<float>.Shared.Return(above);
            ArrayPool<float>.Shared.Return(coverage);
        }
    }

    /// <summary>The space <paramref name="text" /> takes when drawn as <paramref name="style" /> says.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown for a size or line spacing that is not a number greater than zero, or an alignment that is not one of the values.</exception>
    public static TextBounds MeasureText(string text, TextStyle style)
    {
        ArgumentNullException.ThrowIfNull(text);
        Check(style);
        return TextLayout.Set(text, style, 0, 0, null);
    }

    /// <summary>
    ///     Draw <paramref name="text" /> as a watermark: set as <paramref name="style" /> says in a mark of its size, which is
    ///     then placed as <see cref="ImageComposition.Watermark" /> places an image watermark, at
    ///     <paramref name="opacity" />, anchored <paramref name="margin" /> pixels in from the edges or tiled.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown as <see cref="DrawText" /> and <see cref="ImageComposition.Watermark" /> throw.</exception>
    public static void WatermarkText(PixelBuffer image, string text, TextStyle style, Paint paint, WatermarkPosition position, int margin = 0,
        float opacity = 1f)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(text);
        var bounds = MeasureText(text, style);
        if (bounds.Width <= 0)
            return;

        // The mark is the text's box, whole pixels, the text in it at its own alignment.
        var width = (int)Math.Ceiling(bounds.Width);
        var height = (int)Math.Ceiling(bounds.Height);
        using var mark = new PixelBuffer(width, height);
        mark.Pixels.Clear();
        var anchor = style.Alignment switch
        {
            TextAlignment.Center => bounds.Width / 2,
            TextAlignment.Right => bounds.Width,
            _ => 0f,
        };
        DrawText(mark, text, anchor, bounds.Ascent, style, paint);
        ImageComposition.Watermark(image, mark, position, margin, opacity);
    }

    private static void Check(TextStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(style.Font);
        if (!(style.Size > 0) || !float.IsFinite(style.Size))
            throw new ArgumentOutOfRangeException(nameof(style), style.Size, "A text size is a finite number greater than zero.");
        if (!(style.LineSpacing > 0) || !float.IsFinite(style.LineSpacing))
            throw new ArgumentOutOfRangeException(nameof(style), style.LineSpacing, "A line spacing is a finite number greater than zero.");
        if ((uint)style.Alignment > (uint)TextAlignment.Right)
            throw new ArgumentOutOfRangeException(nameof(style), style.Alignment, "Not a text alignment.");
    }
}
