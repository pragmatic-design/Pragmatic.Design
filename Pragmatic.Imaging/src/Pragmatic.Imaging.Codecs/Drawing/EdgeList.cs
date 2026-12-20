using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     The lines of a flattened path, cut to an image of <see cref="Width" /> by <see cref="Height" />. Above and below
///     the image a line is dropped, since the rows there are not drawn. Left and right of it a line is moved onto the edge,
///     vertical there: to the pixels inside, a line further out to the left covers them as fully as one along the edge
///     does, and one to the right not at all. Horizontal lines cover nothing and are dropped.
/// </summary>
/// <remarks>
///     A window narrower than the image cuts the lines the same way, at its own sides: no pixel outside it is drawn, and the
///     pixels inside take the coverage they would have had. A clip uses it to skip what it does not let through.
///     <para>
///         A list is taken with <see cref="Rent(int, int, PixelRectangle)" /> and given back by <see cref="Dispose" />, which keeps it for the next
///         draw on the same thread: a draw allocates no list of its own. A list taken while another is out, as a glyph is
///         rasterized in the middle of a draw, is a new one.
///     </para>
/// </remarks>
internal sealed class EdgeList : ILineSink, IDisposable
{
    [ThreadStatic]
    private static EdgeList? t_spare;

    private float _left;
    private float _top;
    private float _right;
    private float _bottom;
    private EdgeLine[] _lines = [];
    private ContourSurvey _survey;

    private EdgeList()
    {
    }

    public int Width { get; private set; }

    public int Height { get; private set; }

    public int Count { get; private set; }

    /// <summary>The bottom of the lowest line.</summary>
    public float Bottom { get; private set; }

    public Span<EdgeLine> Lines => _lines.AsSpan(0, Count);

    public static EdgeList Rent(int width, int height) => Rent(width, height, new PixelRectangle(0, 0, width, height));

    public static EdgeList Rent(int width, int height, PixelRectangle window)
    {
        var list = t_spare ?? new EdgeList();
        t_spare = null;
        list.Width = width;
        list.Height = height;
        list._left = Math.Max(window.Left, 0);
        list._top = Math.Max(window.Top, 0);
        list._right = Math.Min(window.Right, width);
        list._bottom = Math.Min(window.Bottom, height);
        // The lines are kept with the list, not taken from the shared pool, which another thread or a collection can leave
        // empty (#1182).
        list._lines = KeptArrays.AtLeast(list._lines, 64);
        list._survey.Reset();
        return list;
    }

    /// <summary>
    ///     The rows where two parts of the path can share a pixel, as <see cref="ContourSurvey" /> judges them: runs from a
    ///     first row to the row after the last, in order; or every row.
    /// </summary>
    public ReadOnlySpan<int> RowsToSearch(out bool everyRow) => _survey.RowsToSearch(out everyRow);

    public void DeclareSimple() => _survey.DeclareSimple();

    public void Add(Vector2 from, Vector2 to)
    {
        _survey.Add(from, to);
        if (from.Y == to.Y)
            return;
        var winding = 1f;
        if (from.Y > to.Y)
        {
            (from, to) = (to, from);
            winding = -1f;
        }

        if (to.Y <= _top || from.Y >= _bottom)
            return;
        if (from.Y < _top)
            from = AtY(from, to, _top);
        if (to.Y > _bottom)
            to = AtY(from, to, _bottom);

        // The points where the line crosses the window's left and right sides, in order down the line.
        var first = to;
        var second = to;
        var crossings = 0;
        foreach (var edge in (ReadOnlySpan<float>)[_left, _right])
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
        _lines = KeptArrays.Keepable(_lines);
        Count = 0;
        Bottom = 0;
        t_spare = this;
    }

    private void Append(Vector2 top, Vector2 bottom, float winding)
    {
        if (!(bottom.Y > top.Y))
            return;
        var x0 = Math.Clamp(top.X, _left, _right);
        var x1 = Math.Clamp(bottom.X, _left, _right);
        if (Count == _lines.Length)
        {
            var larger = new EdgeLine[_lines.Length * 2];
            _lines.AsSpan(0, Count).CopyTo(larger);
            _lines = larger;
        }

        _lines[Count++] = new EdgeLine(x0, top.Y, x1, bottom.Y, (x1 - x0) / (bottom.Y - top.Y), winding);
        Bottom = MathF.Max(Bottom, bottom.Y);
    }

    private static Vector2 AtY(Vector2 from, Vector2 to, float y) => new(from.X + (to.X - from.X) * ((y - from.Y) / (to.Y - from.Y)), y);

    private static Vector2 AtX(Vector2 from, Vector2 to, float x) => new(x, from.Y + (to.Y - from.Y) * ((x - from.X) / (to.X - from.X)));
}
