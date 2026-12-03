namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     Paints each glyph from the coverage its font keeps of it, a row at a time through a <see cref="PaintSink" />, so a
///     glyph is painted as a fill of its outline is, with the paint, blend mode, opacity and clip. Its origin is rounded to
///     the nearest quarter of a pixel on each axis, which moves it by an eighth of a pixel at most.
/// </summary>
/// <remarks>
///     Glyphs are painted one after another, so where two overlap the second is painted over the first, rather than the two
///     covering the pixel once as the union of their outlines would.
/// </remarks>
internal readonly struct GlyphPainter(Font font, float size, PaintSink sink, PixelRectangle window, float[] coverage) : IGlyphRun
{
    public void Glyph(ushort glyph, float x, float baseline)
    {
        var quarterX = (int)MathF.Round(x * 4);
        var quarterY = (int)MathF.Round(baseline * 4);
        var (wholeX, wholeY) = (quarterX >> 2, quarterY >> 2);
        var mask = font.Mask(glyph, size, (quarterX & 3) * 4 + (quarterY & 3));
        var left = wholeX + mask.Left;
        var top = wholeY + mask.Top;
        var drawn = new PixelRectangle(left, top, left + mask.Width, top + mask.Height).Intersect(window);
        if (drawn.IsEmpty)
            return;

        var width = drawn.Right - drawn.Left;
        var from = (drawn.Top - top) * mask.Width + drawn.Left - left;
        if (sink.MaskBlock(drawn.Left, drawn.Top, width, drawn.Bottom - drawn.Top, mask.Pixels[from..], mask.Width))
            return;

        for (var y = drawn.Top; y < drawn.Bottom; y++)
        {
            // Only the stretch of the row the glyph reaches: a pixel it does not cover shows nothing of the paint.
            var bytes = mask.Row(y - top).Slice(drawn.Left - left, width);
            var first = bytes.IndexOfAnyExcept((byte)0);
            if (first < 0)
                continue;
            bytes = bytes[first..(bytes.LastIndexOfAnyExcept((byte)0) + 1)];
            var row = coverage.AsSpan(0, bytes.Length);
            for (var i = 0; i < row.Length; i++)
                row[i] = bytes[i] / 255f;
            sink.Row(y, drawn.Left + first, row);
        }
    }
}
