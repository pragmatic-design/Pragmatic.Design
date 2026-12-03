using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     Text set on lines: a glyph for each character from the font's character map (the missing glyph where it has none),
///     each glyph advanced by its width in <c>hmtx</c> and, with kerning on, moved by the pair's kerning; lines broken at
///     <c>\n</c> (a <c>\r</c> is dropped), their baselines the font's line height apart, each aligned against the point.
///     No shaping: no ligatures, no reordering, no contextual forms. A script that needs them is #1005's.
/// </summary>
internal static class TextLayout
{
    /// <summary>The bounds of <paramref name="text" />, and, when <paramref name="into" /> is given, its glyphs added to it with the first baseline at (<paramref name="x" />, <paramref name="y" />).</summary>
    public static TextBounds Set(string text, TextStyle style, float x, float y, VectorPath? into)
    {
        var font = style.Font.Parsed;
        var scale = style.Size / font.UnitsPerEm;
        var ascent = font.Ascender * scale;
        var descent = -font.Descender * scale;
        var lineHeight = (font.Ascender - font.Descender + font.LineGap) * scale * style.LineSpacing;
        var widest = 0f;
        var lines = 0;
        var glyphs = new List<ushort>();
        foreach (var line in text.Replace("\r", "", StringComparison.Ordinal).Split('\n'))
        {
            glyphs.Clear();
            foreach (var rune in line.EnumerateRunes())
                glyphs.Add(font.GlyphId(rune.Value));
            var width = Advance(glyphs, style, scale, x, y + lines * lineHeight, into, measureOnly: true);
            if (into is not null)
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
        }

        return new TextBounds(widest, ascent + (lines - 1) * lineHeight + descent, ascent);
    }

    // The advance of a line; with measureOnly false, its glyphs added from start.
    private static float Advance(List<ushort> glyphs, TextStyle style, float scale, float start, float baseline, VectorPath? into, bool measureOnly)
    {
        var font = style.Font.Parsed;
        var pen = 0f;
        for (var i = 0; i < glyphs.Count; i++)
        {
            var glyph = glyphs[i];
            if (style.Kerning && i > 0)
                pen += font.Kerning(glyphs[i - 1], glyph) * scale;
            if (!measureOnly)
                into!.Append(style.Font.Outline(glyph), new Matrix3x2(scale, 0, 0, -scale, start + pen, baseline));
            pen += font.AdvanceWidth(glyph) * scale;
        }

        return pen;
    }
}
