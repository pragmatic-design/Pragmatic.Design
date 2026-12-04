using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;

namespace Pragmatic.Imaging.Codecs.Svg;

/// <summary>
///     An axis-aligned rectangle in some user space: an element's object bounding box, which a paint server, clip path or
///     mask in <c>objectBoundingBox</c> units is laid out in. It is the box of the geometry alone, without the stroke.
/// </summary>
internal readonly record struct SvgBox(float X, float Y, float Width, float Height)
{
    // Lines this far from the curve they stand for: a box off by it is off by less than a pixel at any size a test draws.
    private const float Tolerance = 0.01f;

    /// <summary>
    ///     True when the box has an area: a paint server or effect in <c>objectBoundingBox</c> units needs one. A side no
    ///     longer than rounding makes it is none: the points of a curve along a line, computed as weighted sums of its
    ///     control points, stray from the line by that much.
    /// </summary>
    public bool HasArea => Width > Rounding(X, Width) && Height > Rounding(Y, Height);

    /// <summary>From the box's unit square to the user space it is in.</summary>
    public Matrix3x2 UnitSquare => Matrix3x2.CreateScale(Width, Height) * Matrix3x2.CreateTranslation(X, Y);

    /// <summary>The box of <paramref name="path" /> mapped by <paramref name="transform" />, or null when the path has no point.</summary>
    public static SvgBox? Of(VectorPath path, Matrix3x2 transform)
    {
        var mapped = new VectorPath();
        mapped.Append(path, transform);
        var sink = new Extent();
        PathFlattener.Flatten(mapped, Tolerance, sink);
        return sink.Box;
    }

    /// <summary>The smallest box that holds both, either of which may be missing.</summary>
    public static SvgBox? Union(SvgBox? a, SvgBox? b)
    {
        if (a is not { } first)
            return b;
        if (b is not { } second)
            return first;
        var left = MathF.Min(first.X, second.X);
        var top = MathF.Min(first.Y, second.Y);
        var right = MathF.Max(first.X + first.Width, second.X + second.Width);
        var bottom = MathF.Max(first.Y + first.Height, second.Y + second.Height);
        return new SvgBox(left, top, right - left, bottom - top);
    }

    // A few float steps at the box's coordinates.
    private static float Rounding(float start, float size) => 1e-5f * MathF.Max(1, MathF.Max(MathF.Abs(start), MathF.Abs(start + size)));

    // The extent of the lines a path flattens to. A class, so the flattener's calls reach the one instance read after.
    private sealed class Extent : ILineSink
    {
        private Vector2 _min = new(float.PositiveInfinity);
        private Vector2 _max = new(float.NegativeInfinity);

        public SvgBox? Box => _min.X <= _max.X ? new SvgBox(_min.X, _min.Y, _max.X - _min.X, _max.Y - _min.Y) : null;

        public void Add(Vector2 from, Vector2 to)
        {
            _min = Vector2.Min(_min, Vector2.Min(from, to));
            _max = Vector2.Max(_max, Vector2.Max(from, to));
        }
    }
}
