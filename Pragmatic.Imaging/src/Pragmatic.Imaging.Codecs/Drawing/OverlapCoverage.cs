using System.Buffers;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     The rows of a fill where the path overlaps itself, found and drawn by the exact area of what the fill rule covers.
///     The accumulation of <see cref="CoverageRasterizer" /> applies the rule to the sum of a pixel's areas, which is the
///     area the rule covers only while the winding inside the pixel stays within 0 and one sign of 1. Where two parts of
///     the path overlap it does not: a pixel half covered by a band drawn twice reads 1, not 0.5 (#1098).
/// </summary>
/// <remarks>
///     <para>
///         A row's lines are put in groups that no pixel shares: lines further apart than a pixel cannot overlap within
///         one. A group is cut into horizontal slabs at every end of a line in it, the lines of each slab put in order
///         along it, and the row overlaps where two lines cross inside a slab, where the winding between two of them
///         reaches 2, or where a winding of +1 and one of −1 come within a pixel of each other. The winding a group starts
///         from is what the groups to its left add up to; when a group adds a different amount at different heights of
///         the row, where a line of it starts or ends, the row is taken as one group instead.
///     </para>
///     <para>
///         A row that overlaps is cut again at every crossing, so that in each slab no two lines cross. There the area the
///         rule covers is bounded by the lines where it starts and stops, which never overlap: those lines, and only
///         those, go into the accumulation, each with a winding of +1 or −1, and its sum is the exact area. Other rows
///         keep the accumulation of every line, so a path that does not overlap itself is drawn as before, byte for byte.
///     </para>
///     <para>
///         FreeType has the same accumulation and the same limit, and samples a glyph 4 × 4 instead when the glyph says it
///         overlaps; Skia samples every pixel. The cut into slabs keeps the area exact.
///     </para>
/// </remarks>
internal partial struct OverlapCoverage
{
    // A crossing, a span or a slab thinner than this is float rounding where two lines meet, not an overlap: at most this
    // much of a pixel's area is left to the accumulation.
    private const float Slack = 1f / 1024;

    // Below this many, an insertion sort: a group holds a handful of lines, and the general sort costs more to set up.
    private const int Few = 32;

    private RowSegment[] _segments;
    private float[] _lefts;
    private float[] _rights;
    private int[] _members;
    private int[] _groups;
    private float[] _entries;
    private float[] _stops;
    private int[] _order;
    private float[] _keys;
    private int _count;
    private int _groupCount;
    private bool _grouped;

    public static OverlapCoverage Rent(int lines) =>
        new()
        {
            _segments = ArrayPool<RowSegment>.Shared.Rent(lines),
            _lefts = ArrayPool<float>.Shared.Rent(lines),
            _rights = ArrayPool<float>.Shared.Rent(lines),
            _members = ArrayPool<int>.Shared.Rent(lines),
            _groups = ArrayPool<int>.Shared.Rent(lines + 1),
            _entries = ArrayPool<float>.Shared.Rent(lines),
            _order = ArrayPool<int>.Shared.Rent(lines),
            _keys = ArrayPool<float>.Shared.Rent(lines),
            _stops = ArrayPool<float>.Shared.Rent(2 * lines + 2),
        };

    public readonly void Return()
    {
        ArrayPool<RowSegment>.Shared.Return(_segments);
        ArrayPool<float>.Shared.Return(_lefts);
        ArrayPool<float>.Shared.Return(_rights);
        ArrayPool<int>.Shared.Return(_members);
        ArrayPool<int>.Shared.Return(_groups);
        ArrayPool<float>.Shared.Return(_entries);
        ArrayPool<int>.Shared.Return(_order);
        ArrayPool<float>.Shared.Return(_keys);
        ArrayPool<float>.Shared.Return(_stops);
    }

    /// <summary>The parts of the <paramref name="active" /> lines within row <paramref name="y" />.</summary>
    public void Collect(ReadOnlySpan<EdgeLine> lines, ReadOnlySpan<int> active, int y)
    {
        _count = 0;
        foreach (var index in active)
        {
            ref readonly var line = ref lines[index];
            var top = MathF.Max(y, line.Y0);
            var bottom = MathF.Min(y + 1, line.Y1);
            if (!(bottom > top))
                continue;
            var segment = new RowSegment(top, bottom, line.X0 + (top - line.Y0) * line.Slope, line.Slope, line.Winding);
            var (a, b) = (segment.X, segment.At(bottom));
            (_lefts[_count], _rights[_count]) = a < b ? (a, b) : (b, a);
            _members[_count] = _count;
            _segments[_count++] = segment;
        }
    }

    /// <summary>Whether the lines <see cref="Collect" /> took overlap somewhere in the row.</summary>
    public bool Overlaps(int y)
    {
        _grouped = false;
        if (_count < 2)
            return false;
        if (_count == 2 && _segments[0].Winding != _segments[1].Winding)
            return Cross(_segments[0], _segments[1]);

        SortByLeft();
        _groupCount = 0;
        var overlaps = false;
        var winding = 0f;
        var start = 0;
        var reach = _rights[_members[0]];
        for (var i = 1; i <= _count; i++)
        {
            if (i < _count && !(_lefts[_members[i]] > reach + 1))
            {
                reach = MathF.Max(reach, _rights[_members[i]]);
                continue;
            }

            _groups[_groupCount] = start;
            _entries[_groupCount++] = winding;
            overlaps |= Group(_members.AsSpan(start, i - start), y, winding, out var net);
            if (float.IsNaN(net))
            {
                if (i == _count)
                    break;
                return Analyse(_members.AsSpan(0, _count), y, 0, out _);
            }

            winding += net;
            overlaps |= i < _count && MathF.Abs(winding) >= 2;
            start = i;
            if (i < _count)
                reach = _rights[_members[i]];
        }

        _groups[_groupCount] = _count;
        _grouped = true;
        return overlaps;
    }

    /// <summary>
    ///     Adds to <paramref name="accumulation" /> the exact area <paramref name="rule" /> covers in row <paramref name="y" />:
    ///     a sum of 0 to 1 a pixel, to be wound by the non-zero rule. Call it after <see cref="Overlaps" /> said true.
    /// </summary>
    public void DepositUnion(int y, int width, FillRule rule, float[] accumulation, ref int left, ref int right)
    {
        if (!_grouped)
        {
            Union(_members.AsSpan(0, _count), y, 0, width, rule, accumulation, ref left, ref right);
            return;
        }

        for (var g = 0; g < _groupCount; g++)
            Union(_members.AsSpan(_groups[g], _groups[g + 1] - _groups[g]), y, _entries[g], width, rule, accumulation, ref left, ref right);
    }

    private void Union(ReadOnlySpan<int> members, int y, float entry, int width, FillRule rule, float[] accumulation, ref int left,
        ref int right)
    {
        var stops = Stops(members, y, true);
        for (var s = 0; s + 1 < stops.Length; s++)
        {
            var (top, bottom) = (stops[s], stops[s + 1]);
            if (!(bottom > top))
                continue;

            var count = Ordered(members, 0.5f * (top + bottom));
            var winding = entry;
            var covered = Covers(winding, rule);
            for (var i = 0; i < count; i++)
            {
                ref readonly var segment = ref _segments[_order[i]];
                winding += segment.Winding;
                var covers = Covers(winding, rule);
                if (covers == covered)
                    continue;
                covered = covers;
                var edge = new EdgeLine(segment.At(top), top, segment.At(bottom), bottom, segment.Slope, covers ? 1f : -1f);
                CoverageRasterizer.Deposit(edge, y, width, accumulation, ref left, ref right);
            }
        }
    }

    private static bool Covers(float winding, FillRule rule) => rule == FillRule.NonZero ? winding != 0 : ((int)winding & 1) != 0;

    // The row's top and bottom, each end of a line inside it and, with crossings, each place two lines cross, in order.
    private Span<float> Stops(ReadOnlySpan<int> members, int y, bool crossings)
    {
        var n = members.Length;
        var capacity = 2 * n + 2 + (crossings ? n * (n - 1) / 2 : 0);
        if (_stops.Length < capacity)
        {
            ArrayPool<float>.Shared.Return(_stops);
            _stops = ArrayPool<float>.Shared.Rent(capacity);
        }

        var count = 0;
        _stops[count++] = y;
        _stops[count++] = y + 1;
        for (var i = 0; i < n; i++)
        {
            ref readonly var segment = ref _segments[members[i]];
            if (segment.Top > y)
                _stops[count++] = segment.Top;
            if (segment.Bottom < y + 1)
                _stops[count++] = segment.Bottom;
            if (!crossings)
                continue;

            for (var j = 0; j < i; j++)
            {
                ref readonly var other = ref _segments[members[j]];
                var from = MathF.Max(segment.Top, other.Top);
                var to = MathF.Min(segment.Bottom, other.Bottom);
                if (!(to > from))
                    continue;
                var before = segment.At(from) - other.At(from);
                var after = segment.At(to) - other.At(to);
                if ((before < 0 && after > 0) || (before > 0 && after < 0))
                    _stops[count++] = from + (to - from) * (before / (before - after));
            }
        }

        var stops = _stops.AsSpan(0, count);
        if (count > Few)
        {
            stops.Sort();
            return stops;
        }

        for (var i = 1; i < count; i++)
        {
            var value = stops[i];
            var j = i - 1;
            for (; j >= 0 && stops[j] > value; j--)
                stops[j + 1] = stops[j];
            stops[j + 1] = value;
        }

        return stops;
    }

    // The lines of a group that pass height y, in order along it: their indices in _order, where each crosses y in _keys.
    private int Ordered(ReadOnlySpan<int> members, float y)
    {
        var count = 0;
        foreach (var member in members)
        {
            ref readonly var segment = ref _segments[member];
            if (!(segment.Top < y && segment.Bottom > y))
                continue;
            _keys[count] = segment.At(y);
            _order[count++] = member;
        }

        if (count > Few)
        {
            _keys.AsSpan(0, count).Sort(_order.AsSpan(0, count));
            return count;
        }

        for (var i = 1; i < count; i++)
        {
            var (key, index) = (_keys[i], _order[i]);
            var j = i - 1;
            for (; j >= 0 && _keys[j] > key; j--)
            {
                _keys[j + 1] = _keys[j];
                _order[j + 1] = _order[j];
            }

            (_keys[j + 1], _order[j + 1]) = (key, index);
        }

        return count;
    }
}
