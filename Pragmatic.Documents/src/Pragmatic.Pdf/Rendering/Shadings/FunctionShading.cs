using System.Numerics;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Rendering.Functions;

namespace Pragmatic.Pdf.Rendering.Shadings;

/// <summary>
///     A function-based shading (ISO 32000-1 §8.7.4.5.2, type 1): the colour of each point of a rectangle of (x, y), the
///     domain, given by a function of the two, the rectangle placed in the shading's space by a matrix. Nothing is painted
///     outside the domain.
/// </summary>
internal sealed class FunctionShading(RenderColourSpace space, Rgba? background, Vector4? box, PdfFunction function, Vector4 domain, Matrix3x2 matrix)
    : Shading(space, background, box)
{
    public override void Paint(PixelBuffer layer, int left, int top, Matrix3x2 toDevice, PdfReadBudget budget)
    {
        if (!Matrix3x2.Invert(matrix * toDevice, out var toDomain))
            return;
        Span<float> xy = stackalloc float[2];
        Span<float> components = stackalloc float[PdfFunction.MaxArity];
        for (var y = 0; y < layer.Height; y++)
        {
            budget.CheckTime(); // each pixel evaluates the function, which may be a PostScript program
            var row = layer.Row(y);
            for (var x = 0; x < layer.Width; x++)
            {
                var point = Vector2.Transform(new Vector2(left + x + 0.5f, top + y + 0.5f), toDomain);
                if (point.X < domain.X || point.X > domain.Z || point.Y < domain.Y || point.Y > domain.W)
                    continue;
                (xy[0], xy[1]) = (point.X, point.Y);
                function.Evaluate(xy, components);
                Put(row, x, Space.ToRgba(components[..Space.Components]));
            }
        }
    }
}
