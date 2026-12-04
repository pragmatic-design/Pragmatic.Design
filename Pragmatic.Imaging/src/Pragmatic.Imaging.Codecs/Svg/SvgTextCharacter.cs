using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;

namespace Pragmatic.Imaging.Codecs.Svg;

/// <summary>
///     One character of a text element as it is laid out: the element whose style it takes (the text or a <c>tspan</c>),
///     its glyph in the font that element names, the size, where its origin falls in the text's user units, and the angle
///     it is turned by, in degrees.
/// </summary>
internal sealed class SvgTextCharacter(SvgFrame owner, int codepoint, Font font, float size)
{
    public SvgFrame Owner { get; } = owner;

    public int Codepoint { get; } = codepoint;

    public Font Font { get; } = font;

    public float Size { get; } = size;

    public ushort Glyph { get; } = font.Parsed.GlyphId(codepoint);

    public Vector2 Origin { get; set; }

    public float Rotate { get; set; }

    /// <summary>The glyph's advance in user units.</summary>
    public float Advance => Font.Parsed.AdvanceWidth(Glyph) * Size / Font.Parsed.UnitsPerEm;
}
