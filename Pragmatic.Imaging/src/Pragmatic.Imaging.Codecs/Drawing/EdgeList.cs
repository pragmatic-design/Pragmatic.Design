using System.Buffers;
using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     The lines of a flattened path, cut to an image of <see cref="Width" /> by <see cref="Height" />. Above and below
///     the image a line is dropped, since the rows there are not drawn. Left and right of it a line is moved onto the edge,
///     vertical there: to the pixels inside, a line further out to the left covers them as fully as one along the edge
///     does, and one to the right not at all. Horizontal lines cover nothing and are dropped.
/// </summary>
internal sealed class EdgeList : ILineSink, IDisposable
{
    private EdgeLine[] _lines = ArrayPool<EdgeLine>.Shared.Rent(64);

    public EdgeList(int width, int height)
    {
        Width = width;
        Height = height;
    }

    public int Width { get; }

    public int Height { get; }

    public int Count { get; private set; }

    /// <summary>The bottom of the lowest line.</summary>
    public float Bottom { get; private set; }

    public Span<EdgeLine> Lines => _lines.AsSpan(0, Count);

    public void Add(Vector2 from, Vector2 to)
    {
        if (from.Y == to.Y)
            return;
        var winding = 1f;
        if (from.Y > to.Y)
        {
            (from, to) = (to, from);
            winding = -1f;
        }

        if (to.Y <= 0 || from.Y >= Height)
            return;
        if (from.Y < 0)
            from = AtY(from, to, 0);
        if (to.Y > Height)
            to = AtY(from, to, Height);

        // The points where the line crosses x = 0 and x = Width, in order down the line.
        var first = to;
        var second = to;
        var crossings = 0;
        foreach (var edge in (ReadOnlySpan<float>)[0f, Width])
        {
            if ((from.X - edge) * (to.X - edge) >= 0)
                continue;
            var point = AtX(from, to, edge);
            if (crossings++ == 0)
                first = point;
            else if (point.Y < first.Y)
                (first, second) = (point, first);
            else
                second = point;
        }

        var start = from;
        if (crossings > 0)
        {
            Append(start, first, winding);
            start = first;
        }

        if (crossings > 1)
        {
            Append(start, second, winding);
            start = second;
        }

        Append(start, to, winding);
    }

    public void Dispose()
    {
        ArrayPool<EdgeLine>.Shared.Return(_lines);
        _lines = [];
        Count = 0;
    }

    private void Append(Vector2 top, Vector2 bottom, float winding)
    {
        if (!(bottom.Y > top.Y))
            return;
        var x0 = Math.Clamp(top.X, 0f, Width);
        var x1 = Math.Clamp(bottom.X, 0f, Width);
        if (Count == _lines.Length)
        {
            var larger = ArrayPool<EdgeLine>.Shared.Rent(_lines.Length * 2);
            _lines.AsSpan(0, Count).CopyTo(larger);
            ArrayPool<EdgeLine>.Shared.Return(_lines);
            _lines = larger;
        }

        _lines[Count++] = new EdgeLine(x0, top.Y, x1, bottom.Y, (x1 - x0) / (bottom.Y - top.Y), winding);
        Bottom = MathF.Max(Bottom, bottom.Y);
    }

    private static Vector2 AtY(Vector2 from, Vector2 to, float y) => new(from.X + (to.X - from.X) * ((y - from.Y) / (to.Y - from.Y)), y);

    private static Vector2 AtX(Vector2 from, Vector2 to, float x) => new(x, from.Y + (to.Y - from.Y) * ((x - from.X) / (to.X - from.X)));
}
