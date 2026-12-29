using System.Numerics;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Rendering.Functions;

namespace Pragmatic.Pdf.Rendering.Shadings;

/// <summary>
///     An axial or radial shading (ISO 32000-1 §8.7.4.5.3, §8.7.4.5.4): each point finds its place s along the shading, 0 at
///     the start and 1 at the end, s maps onto the domain t0 to t1, and the function gives the colour of t. Beyond either end
///     the shading paints only where it is extended. The colours are those of 256 steps of t, as PDFium samples them.
/// </summary>
internal abstract class ParametricShading : Shading
{
    private const int Steps = 256;

    private readonly Rgba[] _steps = new Rgba[Steps];

    protected ParametricShading(RenderColourSpace space, Rgba? background, Vector4? box, PdfFunction function, float t0, float t1, bool extendStart,
        bool extendEnd)
        : base(space, background, box)
    {
        ExtendStart = extendStart;
        ExtendEnd = extendEnd;
        Span<float> t = stackalloc float[1];
        Span<float> components = stackalloc float[PdfFunction.MaxArity];
        for (var i = 0; i < Steps; i++)
        {
            t[0] = t0 + (t1 - t0) * i / Steps;
            function.Evaluate(t, components);
            _steps[i] = space.ToRgba(components[..space.Components]);
        }
    }

    protected bool ExtendStart { get; }

    protected bool ExtendEnd { get; }

    public override void Paint(PixelBuffer layer, int left, int top, Matrix3x2 toDevice, PdfReadBudget budget)
    {
        if (!Matrix3x2.Invert(toDevice, out var toShading))
            return;
        for (var y = 0; y < layer.Height; y++)
        {
            if (y % 64 == 0)
                budget.CheckTime();
            var row = layer.Row(y);
            for (var x = 0; x < layer.Width; x++)
            {
                var point = Vector2.Transform(new Vector2(left + x + 0.5f, top + y + 0.5f), toShading);
                if (!Parameter(point, out var s))
                    continue;
                Put(row, x, _steps[Math.Clamp((int)(s * Steps), 0, Steps - 1)]);
            }
        }
    }

    /// <summary>
    ///     Where <paramref name="point" /> falls along the shading, clamped into 0 to 1 when it lies beyond an extended end;
    ///     false when the shading does not paint it.
    /// </summary>
    protected abstract bool Parameter(Vector2 point, out float s);
}
