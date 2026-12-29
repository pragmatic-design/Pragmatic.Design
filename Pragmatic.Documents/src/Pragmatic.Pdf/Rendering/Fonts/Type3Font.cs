using System.Numerics;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Rendering.Fonts;

/// <summary>
///     A Type 3 font (ISO 32000-1 §9.6.5): each code a content stream, a glyph procedure, drawn through the font matrix into
///     text space under the font's own resources, or the page's when it has none.
/// </summary>
internal sealed class Type3Font(PdfStream?[] procedures, float[] widths, Matrix3x2 fontMatrix, PdfDictionary? resources) : RenderFont
{
    /// <summary>The matrix from glyph space to text space.</summary>
    public Matrix3x2 FontMatrix => fontMatrix;

    /// <summary>The resources the glyph procedures name, null to use those of the content showing the text.</summary>
    public PdfDictionary? Resources => resources;

    public override float Width(int code) => widths[code & 0xFF];

    /// <summary>The glyph procedure of a code, null when the encoding names none or <c>CharProcs</c> lacks it.</summary>
    public PdfStream? ProcedureOf(int code) => procedures[code & 0xFF];
}
