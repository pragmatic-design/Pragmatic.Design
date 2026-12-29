using System.Numerics;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Rendering.Patterns;

/// <summary>
///     A tiling pattern (ISO 32000-1 §8.7.3.3, type 1): a cell of content, clipped to <see cref="Box" />, repeated every
///     <see cref="XStep" /> across and <see cref="YStep" /> up in pattern space. A coloured pattern (PaintType 1) paints in
///     its own colours; an uncoloured one (PaintType 2) paints its shapes in <see cref="Colour" />, chosen with it.
/// </summary>
internal sealed class TilingPattern(PdfStream cell, Vector4 box, float xStep, float yStep, Rgba? colour, Matrix3x2 toDevice) : RenderPattern(toDevice)
{
    public PdfStream Cell { get; } = cell;

    /// <summary>The cell's bounds in pattern space: left, bottom, right, top.</summary>
    public Vector4 Box { get; } = box;

    public float XStep { get; } = xStep;

    public float YStep { get; } = yStep;

    /// <summary>The colour of an uncoloured pattern's shapes; null for a coloured pattern.</summary>
    public Rgba? Colour { get; } = colour;
}
