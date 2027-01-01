using System.Globalization;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Pdf.Redaction;

// Paths (ISO 32000-1 §8.5): a subpath lying wholly inside an area is removed, its construction operators with it, and the
// painting operator when no subpath is left; a path with a subpath crossing an area's edge is painted through a clip that
// leaves the areas out. A path that only sets the clip is kept as it is, since the content it hides would show without it;
// so is a subpath that begins without a move of its own, which needs the point the one before ends at. A shading painted
// with sh fills the clip, and is clipped the same way.
internal sealed partial class ContentRedactor
{
    private readonly List<Subpath> _subpaths = [];
    private bool _clipping;
    private (double X, double Y) _current;

    private void PathOperator(ReadOnlySpan<byte> op, int ordinal, ReadOnlySpan<byte> data)
    {
        Span<double> n = stackalloc double[6];
        switch (op)
        {
            case [(byte)'m'] when _operands.TryNumbers(n[..2]):
                _subpaths.Add(new Subpath(explicitStart: true));
                Point(ordinal, n[0], n[1]);
                break;
            case [(byte)'l'] when _operands.TryNumbers(n[..2]):
                Point(ordinal, n[0], n[1]);
                break;
            case [(byte)'c'] when _operands.TryNumbers(n):
                Point(ordinal, n[0], n[1]);
                Point(ordinal, n[2], n[3]);
                Point(ordinal, n[4], n[5]);
                break;
            case [(byte)'v' or (byte)'y'] when _operands.TryNumbers(n[..4]):
                Point(ordinal, n[0], n[1]);
                Point(ordinal, n[2], n[3]);
                break;
            case [(byte)'h']:
                if (_subpaths.Count > 0 && !_subpaths[^1].Closed)
                {
                    _subpaths[^1].Ops.Add(ordinal);
                    _subpaths[^1].Closed = true;
                    _current = _subpaths[^1].Start;
                }

                break;
            case [(byte)'r', (byte)'e'] when _operands.TryNumbers(n[..4]):
                _subpaths.Add(new Subpath(explicitStart: true));
                Point(ordinal, n[0], n[1]);
                Point(ordinal, n[0] + n[2], n[1]);
                Point(ordinal, n[0] + n[2], n[1] + n[3]);
                Point(ordinal, n[0], n[1] + n[3]);
                _subpaths[^1].Closed = true;
                _current = (n[0], n[1]);
                break;
            case [(byte)'W'] or [(byte)'W', (byte)'*']:
                _clipping = true;
                break;
            case [(byte)'S' or (byte)'s' or (byte)'f' or (byte)'F' or (byte)'B' or (byte)'b']
                or [(byte)'f' or (byte)'B' or (byte)'b', (byte)'*']:
                Paint(ordinal, data);
                break;
            case [(byte)'n']:
                EndPath();
                break;
        }
    }

    /// <summary>Adds a point, in the path's user space, to the subpath being built, beginning one at the current point if none is open.</summary>
    private void Point(int ordinal, double x, double y)
    {
        if (_subpaths.Count == 0 || _subpaths[^1].Closed)
        {
            _subpaths.Add(new Subpath(explicitStart: false) { Start = _current });
            _subpaths[^1].Extend(_ctm.Apply(_current.X, _current.Y));
        }

        var subpath = _subpaths[^1];
        if (subpath.Ops.Count == 0 || subpath.Ops[^1] != ordinal)
            subpath.Ops.Add(ordinal);
        if (subpath.Empty)
            subpath.Start = (x, y);
        subpath.Extend(_ctm.Apply(x, y));
        _current = (x, y);
    }

    private void Paint(int ordinal, ReadOnlySpan<byte> data)
    {
        if (_clipping || _subpaths.Count == 0 || InOverlay)
        {
            EndPath();
            return;
        }

        var dropped = 0;
        var crossing = false;
        foreach (var subpath in _subpaths)
        {
            var bounds = subpath.Bounds;
            if (Hidden || (subpath.ExplicitStart && _context.Holding(bounds)))
            {
                subpath.Dropped = true;
                dropped++;
                if (_context.Checking && !Hidden)
                    _context.Leftover(string.Create(CultureInfo.InvariantCulture, $"a path inside an area, at ({bounds.Left:0.##}, {bounds.Bottom:0.##})"));
            }
            else if (_context.Overlapping(bounds))
            {
                crossing = true;
            }
        }

        if (!_context.Checking && (dropped > 0 || crossing))
            Rewrite(ordinal, dropped, crossing, data);
        EndPath();
    }

    private void Rewrite(int ordinal, int dropped, bool crossing, ReadOnlySpan<byte> data)
    {
        _context.Subpaths += Hidden ? 0 : dropped;
        var first = -1;
        foreach (var subpath in _subpaths)
        {
            foreach (var op in subpath.Ops)
            {
                if (subpath.Dropped)
                    _replacements[op] = [];
                else if (first < 0 || op < first)
                    first = op;
            }
        }

        if (first < 0)
        {
            _replacements[ordinal] = []; // every subpath went: nothing is left to paint
            return;
        }

        if (!crossing)
            return;
        using var prefix = new PooledByteWriter(256);
        var bounds = new List<PdfRectangle>(_context.Areas.Count);
        foreach (var area in _context.Areas)
            bounds.Add(area.Bounds);
        if (!ContentBytes.ExcludeAreas(prefix, bounds, _ctm))
            return;
        var (start, end) = _ops[first];
        ContentBytes.Raw(prefix, data[start..end]);
        _replacements[first] = prefix.WrittenSpan.ToArray();
        var (paintStart, paintEnd) = _ops[ordinal];
        _replacements[ordinal] = [.. data[paintStart..paintEnd], .. "\nQ"u8];
    }

    private void Shading(int ordinal, ReadOnlySpan<byte> data)
    {
        if (_context.Checking)
            return;
        if (Hidden)
        {
            _replacements[ordinal] = [];
            return;
        }

        if (_context.Areas.Count == 0)
            return;
        using var output = new PooledByteWriter(256);
        var bounds = new List<PdfRectangle>(_context.Areas.Count);
        foreach (var area in _context.Areas)
            bounds.Add(area.Bounds);
        if (!ContentBytes.ExcludeAreas(output, bounds, _ctm))
            return;
        var (start, end) = _ops[ordinal];
        ContentBytes.Raw(output, data[start..end]);
        ContentBytes.Raw(output, "\nQ"u8);
        _replacements[ordinal] = output.WrittenSpan.ToArray();
    }

    private void EndPath()
    {
        _subpaths.Clear();
        _clipping = false;
    }

    private sealed class Subpath(bool explicitStart)
    {
        private double _minX = double.PositiveInfinity, _minY = double.PositiveInfinity, _maxX = double.NegativeInfinity, _maxY = double.NegativeInfinity;

        public bool ExplicitStart { get; } = explicitStart;

        public List<int> Ops { get; } = [];

        public (double X, double Y) Start { get; set; }

        public bool Closed { get; set; }

        public bool Dropped { get; set; }

        public bool Empty => double.IsPositiveInfinity(_minX);

        /// <summary>The box around the points, control points included, which holds the curves too.</summary>
        public PdfRectangle Bounds => new(_minX, _minY, _maxX, _maxY);

        public void Extend((double X, double Y) point)
        {
            _minX = Math.Min(_minX, point.X);
            _minY = Math.Min(_minY, point.Y);
            _maxX = Math.Max(_maxX, point.X);
            _maxY = Math.Max(_maxY, point.Y);
        }
    }
}
