using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;

namespace Pragmatic.Pdf.Rendering.Fonts;

/// <summary>The outlines of a font program, whatever its format: glyphs by number, and the matrix from glyph units to text space.</summary>
internal interface IGlyphProgram
{
    /// <summary>The matrix that takes a glyph's units to text space (ISO 32000-1 §9.4.4): 1/1000, or 1/units-per-em for TrueType.</summary>
    Matrix3x2 FontMatrixOf(int glyph);

    /// <summary>Adds the outline of <paramref name="glyph" /> to <paramref name="path" />, its points mapped through <paramref name="transform" />.</summary>
    /// <exception cref="Pragmatic.Imaging.Codecs.Fonts.FontFormatException">Thrown when the glyph's outline cannot be read.</exception>
    void AppendOutline(int glyph, VectorPath path, Matrix3x2 transform);
}
