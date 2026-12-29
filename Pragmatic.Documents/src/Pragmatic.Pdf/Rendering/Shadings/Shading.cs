using System.Numerics;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Rendering.Shadings;

/// <summary>
///     A shading (ISO 32000-1 §8.7.4.3): a colour for each point of the shading's space, drawn into a layer of pixels through
///     a matrix from that space to the device. Pixels the shading does not reach are left transparent; a shading used as a
///     pattern fills those with its background, when it has one, and <c>sh</c> leaves them as they are.
/// </summary>
internal abstract class Shading(RenderColourSpace space, Rgba? background, Vector4? box)
{
    public RenderColourSpace Space { get; } = space;

    /// <summary>The colour a shading pattern paints where the shading itself does not, null for none.</summary>
    public Rgba? Background { get; } = background;

    /// <summary>The shading's bounds in its own space, as left, bottom, right, top; null when unbounded.</summary>
    public Vector4? Box { get; } = box;

    /// <summary>
    ///     Draws the shading into <paramref name="layer" />, 8-bit RGBA whose pixel (0, 0) is the device's
    ///     (<paramref name="left" />, <paramref name="top" />), through <paramref name="toDevice" />. A pixel is coloured at
    ///     its centre.
    /// </summary>
    public abstract void Paint(PixelBuffer layer, int left, int top, Matrix3x2 toDevice, PdfReadBudget budget);

    /// <summary>Writes an opaque colour to pixel <paramref name="x" /> of a row.</summary>
    protected static void Put(Span<byte> row, int x, Rgba colour)
    {
        var o = x * 4;
        (row[o], row[o + 1], row[o + 2], row[o + 3]) = (colour.R, colour.G, colour.B, 255);
    }
}
