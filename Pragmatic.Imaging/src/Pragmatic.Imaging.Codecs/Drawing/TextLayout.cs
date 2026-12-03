namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     Text set on lines: a glyph for each character from the font's character map (the missing glyph where it has none),
///     each glyph advanced by its width in <c>hmtx</c> and, with kerning on, moved by the pair's kerning; lines broken at
///     <c>\n</c> (a <c>\r</c> is dropped), their baselines the font's line height apart, each aligned against the point.
///     No shaping: no ligatures, no reordering, no contextual forms. A script that needs them is #1005's.
/// </summary>
internal static class TextLayout
{
    // The glyphs of a line, kept for the next line set on the thread; null while a layout has them.
    [ThreadStatic]
    private static List<ushort>? t_glyphs;

    /// <summary>The bounds of <paramref name="text" />, and, when <paramref name="into" /> is given, its glyphs handed to it with the first baseline at (<paramref name="x" />, <paramref name="y" />).</summary>
    public static TextBounds Set(string text, TextStyle style, float x, float y, IGlyphRun? into) =>
        into is null ? Set(text, style, x, y, into, hand: false) : Set(text, style, x, y, into, hand: true);

    /// <summary>
    ///     The bounds of <paramref name="text" />, and, with <paramref name="hand" />, its glyphs handed to
    ///     <paramref name="into" />. Generic so that a run passed as a struct is neither boxed nor called through the interface.
    /// </summary>
    public static TextBounds Set<TRun>(string text, TextStyle style, float x, float y, TRun into, bool hand) where TRun : IGlyphRun?
    {
        var font = style.Font.Parsed;
        var scale = style.Size / font.UnitsPerEm;
        var ascent = font.Ascender * scale;
        var descent = -font.Descender * scale;
        var lineHeight = (font.Ascender - font.Descender + font.LineGap) * scale * style.LineSpacing;
        var widest = 0f;
        var lines = 0;
        var glyphs = t_glyphs ?? [];
        t_glyphs = null;
        var rest = text.AsSpan();
        while (true)
        {
            var end = rest.IndexOf('\n');
            var line = end < 0 ? rest : rest[..end];
            glyphs.Clear();
            foreach (var rune in line.EnumerateRunes())
            {
                if (rune.Value != '\r')
                    glyphs.Add(font.GlyphId(rune.Value));
            }

            var width = Advance(glyphs, style, scale, x, y + lines * lineHeight, into, measureOnly: true);
            if (hand)
            {
                var start = style.Alignment switch
                {
                    TextAlignment.Center => x - width / 2,
                    TextAlignment.Right => x - width,
                    _ => x,
                };
                Advance(glyphs, style, scale, start, y + lines * lineHeight, into, measureOnly: false);
            }

            widest = Math.Max(widest, width);
            lines++;
            if (end < 0)
                break;
            rest = rest[(end + 1)..];
        }

        glyphs.Clear();
        t_glyphs = glyphs;
        return new TextBounds(widest, ascent + (lines - 1) * lineHeight + descent, ascent);
    }

    // The advance of a line; with measureOnly false, its glyphs handed to the run from start.
    private static float Advance<TRun>(List<ushort> glyphs, TextStyle style, float scale, float start, float baseline, TRun into, bool measureOnly)
        where TRun : IGlyphRun?
    {
        var font = style.Font.Parsed;
        var pen = 0f;
        for (var i = 0; i < glyphs.Count; i++)
        {
            var glyph = glyphs[i];
            if (style.Kerning && i > 0)
                pen += font.Kerning(glyphs[i - 1], glyph) * scale;
            if (!measureOnly)
                into!.Glyph(glyph, start + pen, baseline);
            pen += font.AdvanceWidth(glyph) * scale;
        }

        return pen;
    }
}
