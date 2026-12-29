using System.Numerics;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Pdf.Rendering.Functions;

namespace Pragmatic.Pdf.Rendering.Shadings;

/// <summary>An axial shading (ISO 32000-1 §8.7.4.5.3, type 2): colour varying along the axis from one point to another.</summary>
internal sealed class AxialShading(RenderColourSpace space, Rgba? background, Vector4? box, PdfFunction function, Vector2 start, Vector2 end,
    float t0, float t1, bool extendStart, bool extendEnd)
    : ParametricShading(space, background, box, function, t0, t1, extendStart, extendEnd)
{
    private readonly Vector2 _axis = end - start;
    private readonly float _lengthSquared = Vector2.Dot(end - start, end - start);

    // The point's projection onto the axis, as a fraction of it; an axis of no length paints nothing.
    protected override bool Parameter(Vector2 point, out float s)
    {
        s = 0f;
        if (!(_lengthSquared > 0f))
            return false;
        s = Vector2.Dot(point - start, _axis) / _lengthSquared;
        if (s < 0f)
        {
            s = 0f;
            return ExtendStart;
        }

        if (s > 1f)
        {
            s = 1f;
            return ExtendEnd;
        }

        return true;
    }
}
