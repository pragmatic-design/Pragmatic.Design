using System.Numerics;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Pdf.Rendering.Functions;

namespace Pragmatic.Pdf.Rendering.Shadings;

/// <summary>
///     A radial shading (ISO 32000-1 §8.7.4.5.4, type 3): a blend of circles from a start circle to an end circle, centre and
///     radius moving together with s. A point takes the largest s whose circle passes through it with a radius of zero or
///     more, s within 0 to 1 or beyond an end the shading extends.
/// </summary>
internal sealed class RadialShading(RenderColourSpace space, Rgba? background, Vector4? box, PdfFunction function, Vector2 centre0, float radius0,
    Vector2 centre1, float radius1, float t0, float t1, bool extendStart, bool extendEnd)
    : ParametricShading(space, background, box, function, t0, t1, extendStart, extendEnd)
{
    private readonly Vector2 _centres = centre1 - centre0;
    private readonly float _radii = radius1 - radius0;

    protected override bool Parameter(Vector2 point, out float s)
    {
        // |p − c(s)|² = r(s)², with c(s) = c0 + s·Δc and r(s) = r0 + s·Δr: a·s² − 2b·s + c = 0.
        var p = point - centre0;
        var a = Vector2.Dot(_centres, _centres) - _radii * _radii;
        var b = Vector2.Dot(p, _centres) + radius0 * _radii;
        var c = Vector2.Dot(p, p) - radius0 * radius0;
        if (MathF.Abs(a) < 1e-9f)
        {
            s = 0f;
            return MathF.Abs(b) > 1e-12f && Accept(c / (2 * b), ref s);
        }

        var discriminant = b * b - a * c;
        s = 0f;
        if (discriminant < 0)
            return false;
        var root = MathF.Sqrt(discriminant);
        var larger = Math.Max((b + root) / a, (b - root) / a);
        var smaller = Math.Min((b + root) / a, (b - root) / a);
        return Accept(larger, ref s) || Accept(smaller, ref s);
    }

    // The root, if its circle has a radius of zero or more and it lies within the shading or beyond an end it extends.
    private bool Accept(float root, ref float s)
    {
        if (!float.IsFinite(root) || radius0 + root * _radii < 0)
            return false;
        if (root < 0)
        {
            if (!ExtendStart)
                return false;
            s = 0f;
            return true;
        }

        if (root > 1)
        {
            if (!ExtendEnd)
                return false;
            s = 1f;
            return true;
        }

        s = root;
        return true;
    }
}
