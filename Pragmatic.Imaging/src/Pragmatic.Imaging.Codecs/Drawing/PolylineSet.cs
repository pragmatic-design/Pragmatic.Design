using System.Numerics;
using System.Runtime.InteropServices;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     A path's contours as polylines, open or closed, for the stroker and the dasher: the points of each in order, a point
///     that repeats the one before it dropped, and a closed one without its closing point. A contour of one point is a path
///     that drew a line of no length; a contour that only moved is not kept, since nothing draws it.
/// </summary>
internal sealed class PolylineSet : ILineSink
{
    private readonly List<Vector2> _points = [];
    private readonly List<PolylineContour> _contours = [];
    private int _start = -1;
    private bool _drawn;

    public ReadOnlySpan<PolylineContour> Contours => CollectionsMarshal.AsSpan(_contours);

    public ReadOnlySpan<Vector2> Points(PolylineContour contour) => CollectionsMarshal.AsSpan(_points).Slice(contour.Start, contour.Count);

    public void Begin(Vector2 point)
    {
        End(false);
        _start = _points.Count;
        _points.Add(point);
    }

    /// <summary>A line on from the last point, <paramref name="from" />: only <paramref name="to" /> is kept.</summary>
    public void Add(Vector2 from, Vector2 to)
    {
        if (_start < 0)
            Begin(from);
        if (to != _points[^1])
            _points.Add(to);
        _drawn = true;
    }

    public void End(bool closed)
    {
        if (_start < 0)
            return;
        var count = _points.Count - _start;
        // An open contour that comes back to its start keeps the point: it has caps there, not a join.
        if (closed && count > 1 && _points[^1] == _points[_start])
        {
            _points.RemoveAt(_points.Count - 1);
            count--;
        }

        if (_drawn)
            _contours.Add(new PolylineContour(_start, count, closed && count > 1));
        else
            _points.RemoveRange(_start, count);
        _start = -1;
        _drawn = false;
    }

    /// <summary>Empty again, keeping the room it had; a set that grew past <paramref name="mostKept" /> points lets it go.</summary>
    public void Clear(int mostKept = int.MaxValue)
    {
        _points.Clear();
        _contours.Clear();
        if (_points.Capacity > mostKept)
            _points.Capacity = 0;
        _start = -1;
        _drawn = false;
    }

    /// <summary>A whole polyline at once, as the dasher cuts them.</summary>
    public void AddContour(ReadOnlySpan<Vector2> points, bool closed)
    {
        End(false);
        Begin(points[0]);
        _drawn = true;
        for (var i = 1; i < points.Length; i++)
            Add(points[i - 1], points[i]);
        End(closed);
    }
}
