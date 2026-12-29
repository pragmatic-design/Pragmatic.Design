using System.Numerics;

namespace Pragmatic.Pdf.Rendering.Shadings;

/// <summary>
///     A tensor-product patch (ISO 32000-1 §8.7.4.5.8): sixteen control points, <c>p[i, j]</c> at index <c>4i + j</c>, i the
///     step along u and j along v, and the colours of its four corners, c00, c03, c33 and c30 as the stream gives them. A
///     Coons patch (§8.7.4.5.7) is the tensor patch whose four inner points are made from its twelve boundary points.
/// </summary>
internal sealed class TensorPatch(Vector2[] points, Vector3[] corners)
{
    /// <summary>The control points, <c>p[i, j]</c> at <c>4i + j</c>.</summary>
    public Vector2[] Points { get; } = points;

    /// <summary>The corner colours: c00, c03, c33, c30.</summary>
    public Vector3[] Corners { get; } = corners;

    /// <summary>The order the stream lists the twelve boundary points in, as indices into <see cref="Points" />.</summary>
    public static ReadOnlySpan<int> Boundary => [0, 1, 2, 3, 7, 11, 15, 14, 13, 12, 8, 4];

    /// <summary>The order a tensor patch's stream lists its four inner points in.</summary>
    public static ReadOnlySpan<int> Inner => [5, 6, 10, 9];

    /// <summary>Makes the inner points of a Coons patch from its boundary (§8.7.4.5.8, the formulas for p11, p12, p21 and p22).</summary>
    public static void FillCoonsInterior(Vector2[] p)
    {
        Vector2 P(int i, int j) => p[4 * i + j];
        p[5] = (-4 * P(0, 0) + 6 * (P(0, 1) + P(1, 0)) - 2 * (P(0, 3) + P(3, 0)) + 3 * (P(3, 1) + P(1, 3)) - P(3, 3)) / 9;
        p[6] = (-4 * P(0, 3) + 6 * (P(0, 2) + P(1, 3)) - 2 * (P(0, 0) + P(3, 3)) + 3 * (P(3, 2) + P(1, 0)) - P(3, 0)) / 9;
        p[10] = (-4 * P(3, 3) + 6 * (P(3, 2) + P(2, 3)) - 2 * (P(3, 0) + P(0, 3)) + 3 * (P(0, 2) + P(2, 0)) - P(0, 0)) / 9;
        p[9] = (-4 * P(3, 0) + 6 * (P(3, 1) + P(2, 0)) - 2 * (P(3, 3) + P(0, 0)) + 3 * (P(0, 1) + P(2, 3)) - P(0, 3)) / 9;
    }

    /// <summary>The point of the surface at (<paramref name="u" />, <paramref name="v" />), each 0 to 1.</summary>
    public Vector2 At(float u, float v)
    {
        Span<float> bu = stackalloc float[4];
        Span<float> bv = stackalloc float[4];
        Bernstein(u, bu);
        Bernstein(v, bv);
        var point = Vector2.Zero;
        for (var i = 0; i < 4; i++)
            for (var j = 0; j < 4; j++)
                point += Points[4 * i + j] * (bu[i] * bv[j]);
        return point;
    }

    /// <summary>The colour at (<paramref name="u" />, <paramref name="v" />): the corners mixed bilinearly.</summary>
    public Vector3 ColourAt(float u, float v)
    {
        // c00 at (0, 0), c03 at (0, 1), c33 at (1, 1), c30 at (1, 0).
        var atU0 = Vector3.Lerp(Corners[0], Corners[1], v);
        var atU1 = Vector3.Lerp(Corners[3], Corners[2], v);
        return Vector3.Lerp(atU0, atU1, u);
    }

    private static void Bernstein(float t, Span<float> b)
    {
        var s = 1 - t;
        b[0] = s * s * s;
        b[1] = 3 * t * s * s;
        b[2] = 3 * t * t * s;
        b[3] = t * t * t;
    }
}
