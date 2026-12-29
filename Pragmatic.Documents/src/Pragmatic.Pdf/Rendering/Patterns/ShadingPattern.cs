using System.Numerics;
using Pragmatic.Pdf.Rendering.Shadings;

namespace Pragmatic.Pdf.Rendering.Patterns;

/// <summary>A shading pattern (ISO 32000-1 §8.7.4.2, type 2): a shading painted wherever the shape covers.</summary>
internal sealed class ShadingPattern(Shading shading, Matrix3x2 toDevice) : RenderPattern(toDevice)
{
    public Shading Shading { get; } = shading;
}
