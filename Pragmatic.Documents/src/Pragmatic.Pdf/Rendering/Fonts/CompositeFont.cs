using System.Numerics;
using Pragmatic.Pdf.Extraction;

namespace Pragmatic.Pdf.Rendering.Fonts;

/// <summary>
///     A Type 0 font (ISO 32000-1 §9.7): codes read through its CMap, each turned into a CID, the CID into a glyph of the
///     descendant's program, its width from <c>W</c> and <c>DW</c>, and in vertical writing its advance and position vector
///     from <c>DW2</c>.
/// </summary>
internal sealed class CompositeFont(
    IGlyphProgram? program,
    CMap encoding,
    Func<int, int, int> glyphOfCid,
    CidWidths? widths,
    float defaultWidth,
    (float OriginY, float Advance) defaultVertical) : OutlineFont(program)
{
    public override int NextCode(ReadOnlySpan<byte> bytes, out int code) => encoding.NextCode(bytes, out code);

    public override float Width(int code) => (float)(widths?.Of(encoding.ToCid(code)) ?? defaultWidth);

    public override (float Advance, Vector2 Origin) Vertical(int code) =>
        (defaultVertical.Advance, new Vector2(Width(code) / 2, defaultVertical.OriginY));

    /// <summary>The glyph of a code: its CID through the descendant's map, the code itself passed for a substitute that reads ToUnicode.</summary>
    protected override int GlyphOf(int code) => glyphOfCid(encoding.ToCid(code), code);
}
