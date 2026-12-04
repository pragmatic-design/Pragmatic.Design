using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;

namespace Pragmatic.Imaging.Codecs.Svg;

internal sealed partial class SvgRenderer
{
    /// <summary>
    ///     Draws a text element: its characters laid out, then each run of them that one element styles filled and stroked
    ///     as that element says, a gradient in bounding box units laid out on the whole text. Under an opacity the text is
    ///     drawn on a layer of its own, as a group is.
    /// </summary>
    private void Text(SvgFrame frame, SvgState state)
    {
        var characters = TextCharacters(frame, state);
        if (characters.Count == 0)
            return;
        // The boxes a gradient in bounding box units is laid out on: the cells for a fill, the ink for a stroke.
        var cells = TextCells(characters);
        var ink = TextOutline(characters, 0, characters.Count);
        Group(frame, state, inner =>
        {
            for (var start = 0; start < characters.Count;)
            {
                var owner = characters[start].Owner;
                var end = start + 1;
                while (end < characters.Count && ReferenceEquals(characters[end].Owner, owner))
                    end++;
                var outline = TextOutline(characters, start, end);
                // A tspan's own clip path or mask (SVG 2) applies to its characters; the text's has been applied already.
                if (ReferenceEquals(owner, frame))
                    TextRun(owner, inner, outline, cells, ink);
                else
                    Effects(owner, inner, drawn => TextRun(owner, drawn, outline, cells, ink));
                start = end;
            }
        });
    }

    private void TextRun(SvgFrame owner, SvgState state, VectorPath outline, VectorPath cells, VectorPath ink)
    {
        if (owner.Value("visibility")?.Trim() is "hidden" or "collapse")
            return;
        if (_clipping)
        {
            var clipRule = owner.Value("clip-rule")?.Trim() == "evenodd" ? FillRule.EvenOdd : FillRule.NonZero;
            ImageDrawing.Fill(state.Canvas.Target, Mapped(outline, state.Transform), Opaque, clipRule, clip: state.Canvas.Mask);
            return;
        }

        var fill = Paint(new SvgPaintTarget(owner, state, cells), "fill", SvgColor.Black);
        var stroke = Paint(new SvgPaintTarget(owner, state, ink), "stroke", null);
        var style = stroke is null ? null : StrokeStyle(owner, state);
        if (fill is not null || style is not null)
            Draw(owner, state, outline, fill, stroke, style, 1);
    }

    /// <summary>The outlines of the glyphs from <paramref name="start" /> to <paramref name="end" />, in the text's user units.</summary>
    private static VectorPath TextOutline(List<SvgTextCharacter> characters, int start, int end)
    {
        var path = new VectorPath();
        for (var i = start; i < end; i++)
            path.Append(characters[i].Font.Outline(characters[i].Glyph), Placed(characters[i]));
        return path;
    }

    /// <summary>
    ///     The text's bounding box as a path: each character's cell, its advance wide and from the font's ascender to its
    ///     descender, turned and placed as its glyph is. This box, not the glyphs' ink, is the one a gradient in bounding box
    ///     units is laid out on, as the references lay it out; a clip path or mask takes the ink's (Bounds).
    /// </summary>
    private static VectorPath TextCells(List<SvgTextCharacter> characters)
    {
        var path = new VectorPath();
        foreach (var character in characters)
        {
            var font = character.Font.Parsed;
            var cell = new VectorPath().AddRectangle(0, font.Descender, font.AdvanceWidth(character.Glyph), font.Ascender - font.Descender);
            path.Append(cell, Placed(character));
        }

        return path;
    }

    // From the glyph's font units, y up, to the text's user units: scaled to the size, turned, at the character's origin.
    private static Matrix3x2 Placed(SvgTextCharacter character)
    {
        var scale = character.Size / character.Font.Parsed.UnitsPerEm;
        var place = new Matrix3x2(scale, 0, 0, -scale, 0, 0);
        if (character.Rotate != 0)
            place *= Matrix3x2.CreateRotation(character.Rotate * MathF.PI / 180);
        return place * Matrix3x2.CreateTranslation(character.Origin);
    }
}
