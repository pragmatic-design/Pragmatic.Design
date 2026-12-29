using System.Numerics;

namespace Pragmatic.Pdf.Rendering.Fonts;

/// <summary>
///     A font dictionary as a page renderer uses it (ISO 32000-1 §9.2–9.7): the codes a shown string holds, the advance of
///     each, and the writing mode. What a code draws is the concern of the kind of font, outlines or Type 3 procedures.
/// </summary>
internal abstract class RenderFont
{
    /// <summary>True for a composite font whose CMap writes top to bottom (WMode 1).</summary>
    public bool IsVertical { get; init; }

    /// <summary>The next code in <paramref name="bytes" />, and how many bytes it took: one for a simple font, as its CMap says for a composite one.</summary>
    public virtual int NextCode(ReadOnlySpan<byte> bytes, out int code)
    {
        code = bytes[0];
        return 1;
    }

    /// <summary>The horizontal advance of a code in text space for a font size of 1: its width over 1000, or through a Type 3 font's matrix.</summary>
    public abstract float Width(int code);

    /// <summary>
    ///     In vertical writing (§9.7.4.3), the vertical advance of a code (negative: down the page) and the position vector
    ///     from its vertical origin to its horizontal one, both for a font size of 1.
    /// </summary>
    public virtual (float Advance, Vector2 Origin) Vertical(int code) => (-1f, new Vector2(Width(code) / 2, 0.88f));
}
