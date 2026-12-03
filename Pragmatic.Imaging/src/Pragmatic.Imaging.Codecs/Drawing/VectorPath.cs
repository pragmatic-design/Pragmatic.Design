using System.Numerics;
using System.Runtime.InteropServices;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     A shape to draw: contours of straight lines, quadratic and cubic Béziers and elliptical arcs, in pixel coordinates
///     with y down, where (0, 0) is the top-left corner of the top-left pixel. Each call adds to it and returns it, so a
///     shape reads as one expression.
/// </summary>
/// <remarks>
///     A segment added with no contour open starts one at the current point: (0, 0) at first, a closed contour's start after
///     <see cref="Close" />. A fill closes every contour, closed or not. An arc becomes cubic Béziers as it is added, so
///     <see cref="Transform" /> maps every shape exactly.
/// </remarks>
public sealed class VectorPath
{
    // A cubic of a quarter circle with these control points is within 0.03% of the radius of the circle.
    private const float Kappa = 0.5522847498f;

    private readonly List<PathVerb> _verbs = [];
    private readonly List<Vector2> _points = [];
    private Vector2 _start;
    private Vector2 _current;
    private bool _open;

    /// <summary>True when nothing has been added.</summary>
    public bool IsEmpty => _verbs.Count == 0;

    internal ReadOnlySpan<PathVerb> Verbs => CollectionsMarshal.AsSpan(_verbs);

    internal ReadOnlySpan<Vector2> Points => CollectionsMarshal.AsSpan(_points);

    /// <summary>Start a new contour at (<paramref name="x" />, <paramref name="y" />).</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when a coordinate is not a finite number.</exception>
    public VectorPath MoveTo(float x, float y)
    {
        var point = Point(x, y);
        _verbs.Add(PathVerb.Move);
        _points.Add(point);
        _start = _current = point;
        _open = true;
        return this;
    }

    /// <summary>A straight line from the current point to (<paramref name="x" />, <paramref name="y" />).</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when a coordinate is not a finite number.</exception>
    public VectorPath LineTo(float x, float y)
    {
        var point = Point(x, y);
        Open();
        _verbs.Add(PathVerb.Line);
        _points.Add(point);
        _current = point;
        return this;
    }

    /// <summary>A quadratic Bézier from the current point, pulled towards (<paramref name="cx" />, <paramref name="cy" />), to (<paramref name="x" />, <paramref name="y" />).</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when a coordinate is not a finite number.</exception>
    public VectorPath QuadraticTo(float cx, float cy, float x, float y)
    {
        var control = Point(cx, cy);
        var end = Point(x, y);
        Open();
        _verbs.Add(PathVerb.Quadratic);
        _points.Add(control);
        _points.Add(end);
        _current = end;
        return this;
    }

    /// <summary>A cubic Bézier from the current point, with two control points, to (<paramref name="x" />, <paramref name="y" />).</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when a coordinate is not a finite number.</exception>
    public VectorPath CubicTo(float c1x, float c1y, float c2x, float c2y, float x, float y)
    {
        var first = Point(c1x, c1y);
        var second = Point(c2x, c2y);
        var end = Point(x, y);
        Open();
        AddCubic(first, second, end);
        return this;
    }

    /// <summary>
    ///     An elliptical arc from the current point to (<paramref name="x" />, <paramref name="y" />), as SVG's <c>A</c>
    ///     command draws it: radii <paramref name="rx" /> and <paramref name="ry" />, the ellipse turned by
    ///     <paramref name="rotation" /> degrees, the larger or smaller of the two arcs that fit, turning clockwise on the
    ///     screen when <paramref name="sweep" /> is true. Radii too small to reach are scaled up until they do; a zero radius
    ///     draws a straight line.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when a value is not a finite number.</exception>
    public VectorPath ArcTo(float rx, float ry, float rotation, bool largeArc, bool sweep, float x, float y)
    {
        Finite(rx, nameof(rx));
        Finite(ry, nameof(ry));
        Finite(rotation, nameof(rotation));
        var end = Point(x, y);
        Open();
        EllipticalArc.Append(this, _current, rx, ry, rotation, largeArc, sweep, end);
        return this;
    }

    /// <summary>A straight line back to the contour's start, which ends the contour.</summary>
    public VectorPath Close()
    {
        if (!_open)
            return this;
        _verbs.Add(PathVerb.Close);
        _current = _start;
        _open = false;
        return this;
    }

    /// <summary>A closed rectangle, clockwise on the screen from its top-left corner.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when a value is not a finite number.</exception>
    public VectorPath AddRectangle(float x, float y, float width, float height)
    {
        Finite(width, nameof(width));
        Finite(height, nameof(height));
        return MoveTo(x, y).LineTo(x + width, y).LineTo(x + width, y + height).LineTo(x, y + height).Close();
    }

    /// <summary>A closed ellipse centred on (<paramref name="cx" />, <paramref name="cy" />), clockwise on the screen from its rightmost point, as four cubic Béziers.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when a value is not a finite number.</exception>
    public VectorPath AddEllipse(float cx, float cy, float rx, float ry)
    {
        Finite(rx, nameof(rx));
        Finite(ry, nameof(ry));
        var kx = rx * Kappa;
        var ky = ry * Kappa;
        MoveTo(cx + rx, cy);
        AddCubic(new Vector2(cx + rx, cy + ky), new Vector2(cx + kx, cy + ry), new Vector2(cx, cy + ry));
        AddCubic(new Vector2(cx - kx, cy + ry), new Vector2(cx - rx, cy + ky), new Vector2(cx - rx, cy));
        AddCubic(new Vector2(cx - rx, cy - ky), new Vector2(cx - kx, cy - ry), new Vector2(cx, cy - ry));
        AddCubic(new Vector2(cx + kx, cy - ry), new Vector2(cx + rx, cy - ky), new Vector2(cx + rx, cy));
        return Close();
    }

    /// <summary>Map every point through <paramref name="matrix" />: what is already in the path, and the current point the next segment starts from.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the matrix holds a value that is not a finite number.</exception>
    public VectorPath Transform(Matrix3x2 matrix)
    {
        if (!float.IsFinite(matrix.M11) || !float.IsFinite(matrix.M12) || !float.IsFinite(matrix.M21) || !float.IsFinite(matrix.M22)
            || !float.IsFinite(matrix.M31) || !float.IsFinite(matrix.M32))
            throw new ArgumentOutOfRangeException(nameof(matrix), matrix, "A transform's values must be finite numbers.");

        var points = CollectionsMarshal.AsSpan(_points);
        for (var i = 0; i < points.Length; i++)
            points[i] = Vector2.Transform(points[i], matrix);
        _start = Vector2.Transform(_start, matrix);
        _current = Vector2.Transform(_current, matrix);
        return this;
    }

    internal void AddCubic(Vector2 first, Vector2 second, Vector2 end)
    {
        _verbs.Add(PathVerb.Cubic);
        _points.Add(first);
        _points.Add(second);
        _points.Add(end);
        _current = end;
    }

    internal void AddLine(Vector2 end)
    {
        _verbs.Add(PathVerb.Line);
        _points.Add(end);
        _current = end;
    }

    /// <summary>Every contour of <paramref name="source" />, each point mapped through <paramref name="transform" />, as new contours of this path.</summary>
    internal void Append(VectorPath source, Matrix3x2 transform)
    {
        if (source.IsEmpty)
            return;
        Close();
        var points = source.Points;
        foreach (var point in points)
            _points.Add(Vector2.Transform(point, transform));
        _verbs.AddRange(source.Verbs);
        _start = Vector2.Transform(source._start, transform);
        _current = Vector2.Transform(source._current, transform);
        _open = source._open;
    }

    private void Open()
    {
        if (!_open)
            MoveTo(_current.X, _current.Y);
    }

    private static Vector2 Point(float x, float y)
    {
        Finite(x, nameof(x));
        Finite(y, nameof(y));
        return new Vector2(x, y);
    }

    private static void Finite(float value, string name)
    {
        if (!float.IsFinite(value))
            throw new ArgumentOutOfRangeException(name, value, "A path's values must be finite numbers.");
    }
}
