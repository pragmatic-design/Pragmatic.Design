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
///         along it, and the row overlaps where two lines cross inside a slab, or where two windings the accumulation
///         cannot tell apart come within a pixel of each other: under non-zero, two of opposite sign, or 0 and one of 2
///         or more; under even-odd, two that differ by 2 or more. A wide band wound twice is not an overlap by itself:
///         inside it the accumulation is already exact. The winding a group starts
///         from is what the groups to its left add up to; when a group adds a different amount at different heights of
///         the row, where a line of it starts or ends, it is taken together with the group after it. A row whose lines
///         all cross it, in the same order at its top and its bottom, with windings of 0 and one other value, is clean at a
///         glance (<see cref="Untangled" />). Rows <see cref="ContourSurvey" /> finds no two parts of the path in are not
///         searched at all.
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
///     <para>
///         Both cuts cost the slabs times the lines of a group, and a group's lines can cross at every pair. A row with a group
///         of hundreds of lines within a pixel of each other is not searched, and a group whose exact area would cost as much
///         is not cut: either is sampled on 16 lines across the row, the rule applied on each, a band high. A fill then costs
///         at most the square of the lines a group may hold, not the cube of every line in a row.
///     </para>
/// </remarks>
internal partial struct OverlapCoverage
{
    // A crossing, a span or a slab thinner than this is float rounding where two lines meet, not an overlap: at most this
    // much of a pixel's area is left to the accumulation.
    private const float Slack = 1f / 1024;

    // Below this many, an insertion sort: a group holds a handful of lines, and the general sort costs more to set up.
    private const int Few = 32;

    // What the search of a group, and then its exact area, may each cost: the slabs it is cut into times its lines, every
    // slab sorting them. A group of a handful of lines spends a few hundred. Hundreds of lines within a pixel of each other,
    // as text squeezed to a few pixels lays its glyphs, cut at every end and every crossing, took seconds for one row. A
    // group grows when it is taken in with the next, and past this it stops costing: a row spends at most a few hundred
    // times this.
    private const long WorkPerGroup = 1 << 16;

    // The lines a row or a group past WorkPerGroup is sampled on.
    private const int Bands = 16;

    private RowSegment[] _segments;
    private float[] _lefts;
    private float[] _rights;
    private int[] _members;
    private int[] _groups;
    private float[] _entries;
    private float[] _stops;
    private int[] _order;
    private float[] _keys;
    private float[] _spanWindings;
    private int[] _spanFirsts;
    private int[] _spanLasts;
    private int[] _spanOrder;
    private int[] _spanKeys;
    private OpenWindings _open;

    // The order by left of the last row searched, as indices of lines, and what Collect needs to start from it: for each
    // line, its segment in this row and the row it was last seen in, for each segment its line.
    private int[] _previous;
    private int[] _slots;
    private int[] _seen;
    private int[] _lineOf;
    private int _previousCount;
    private int _stamp;
    private int _fresh;
    private int _count;
    private int _groupCount;
    private int _spanCount;
    private bool _abandoned;
    private bool _grouped;
    private FillRule _rule;

    // The arrays of the last fill on this thread, kept for the next: a fill takes a dozen of them, several of one length, and
    // taking them from the shared pool on every fill lets another thread drawing at the same time take one first.
    [ThreadStatic]
    private static OverlapCoverage t_spare;

    [ThreadStatic]
    private static bool t_kept;

    /// <summary>The arrays for a fill of <paramref name="lines" /> lines: those this thread kept, grown where too short.</summary>
    public static OverlapCoverage Rent(int lines)
    {
        var scratch = t_kept ? t_spare : default;
        (t_spare, t_kept) = (default, false);
        scratch._segments = AtLeast(scratch._segments, lines);
        scratch._lefts = AtLeast(scratch._lefts, lines);
        scratch._rights = AtLeast(scratch._rights, lines);
        scratch._members = AtLeast(scratch._members, lines);
        scratch._groups = AtLeast(scratch._groups, lines + 1);
        scratch._entries = AtLeast(scratch._entries, lines);
        scratch._order = AtLeast(scratch._order, lines);
        scratch._keys = AtLeast(scratch._keys, lines);
        scratch._stops = AtLeast(scratch._stops, 2 * lines + 2);
        scratch._spanWindings = AtLeast(scratch._spanWindings, 16);
        scratch._spanFirsts = AtLeast(scratch._spanFirsts, 16);
        scratch._spanLasts = AtLeast(scratch._spanLasts, 16);
        // The span arrays grow together: each is as long as the others.
        scratch._spanOrder = AtLeast(scratch._spanOrder, scratch._spanWindings.Length);
        scratch._spanKeys = AtLeast(scratch._spanKeys, scratch._spanWindings.Length);
        scratch._previous = AtLeast(scratch._previous, lines);
        scratch._slots = AtLeast(scratch._slots, lines);
        scratch._seen = AtLeast(scratch._seen, lines);
        scratch._lineOf = AtLeast(scratch._lineOf, lines);
        // A stamp left by the last fill would say its lines are in this one's rows.
        scratch._seen.AsSpan(0, lines).Clear();
        (scratch._stamp, scratch._previousCount) = (0, 0);
        return scratch;
    }

    /// <summary>Keeps the arrays for the next fill on this thread, unless a fill in progress there has kept its own.</summary>
    public readonly void Return()
    {
        if (t_kept)
            return;
        (t_spare, t_kept) = (this, true);
    }

    private static T[] AtLeast<T>(T[]? array, int length) => array is not null && array.Length >= length ? array : new T[length];

    /// <summary>
    ///     The parts of the <paramref name="active" /> lines within row <paramref name="y" />, kept in the order of
    ///     <paramref name="active" /> for <see cref="DepositCollected" />, and put in the order the last row searched had them
    ///     in by left, for <see cref="Overlaps" /> to sort from: from one row to the next few lines change places.
    /// </summary>
    public void Collect(ReadOnlySpan<EdgeLine> lines, ReadOnlySpan<int> active, int y)
    {
        _count = 0;
        var stamp = ++_stamp;
        foreach (var index in active)
        {
            ref readonly var line = ref lines[index];
            var top = MathF.Max(y, line.Y0);
            var bottom = MathF.Min(y + 1, line.Y1);
            if (!(bottom > top))
                continue;
            var (a, b) = (line.X0 + (top - line.Y0) * line.Slope, line.X0 + (bottom - line.Y0) * line.Slope);
            (_lefts[_count], _rights[_count]) = a < b ? (a, b) : (b, a);
            (_slots[index], _seen[index], _lineOf[_count]) = (_count, stamp, index);
            _segments[_count++] = new RowSegment(top, bottom, a, b, line.Slope, line.Winding);
        }

        // The lines of the last row still here, in its order, marked as placed; then the lines new to this one.
        var placed = 0;
        for (var k = 0; k < _previousCount; k++)
        {
            var index = _previous[k];
            if (_seen[index] != stamp)
                continue;
            _members[placed++] = _slots[index];
            _seen[index] = -stamp;
        }

        _fresh = _count - placed;
        for (var i = 0; i < _count && placed < _count; i++)
        {
            if (_seen[_lineOf[i]] == stamp)
                _members[placed++] = i;
        }
    }

    /// <summary>
    ///     Adds to <paramref name="accumulation" /> every part <see cref="Collect" /> took, as the rasterizer would from the
    ///     lines: the same numbers in the same order. For a row <see cref="Overlaps" /> found clean.
    /// </summary>
    public readonly void DepositCollected(int width, float[] accumulation, ref int left, ref int right)
    {
        for (var i = 0; i < _count; i++)
        {
            ref readonly var segment = ref _segments[i];
            CoverageRasterizer.Deposit(segment.Top, segment.Bottom, segment.X, segment.XBottom, segment.Winding, width, accumulation,
                ref left, ref right);
        }
    }

    /// <summary>
    ///     Whether the lines <see cref="Collect" /> took overlap somewhere in the row, where the accumulation would wind a
    ///     pixel by <paramref name="rule" /> to the wrong area.
    /// </summary>
    /// <remarks>
    ///     <paramref name="shortcut" /> false leaves out <see cref="Untangled" />, for a test to hold it against the search.
    /// </remarks>
    public bool Overlaps(int y, FillRule rule, bool shortcut = true)
    {
        _rule = rule;
        _grouped = false;
        _abandoned = false;
        if (_count < 2)
            return false;
        if (_count == 2 && _segments[0].Winding != _segments[1].Winding)
            return Cross(_segments[0], _segments[1]);

        SortByLeft();
        if (shortcut && Untangled(y))
            return false;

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

            var found = Group(_members.AsSpan(start, i - start), y, winding, out var net);
            if (_abandoned)
            {
                // A group past what its search may spend: the row is taken as overlapping, and DepositUnion samples it.
                return true;
            }

            if (float.IsNaN(net) && i < _count)
            {
                // The group adds different windings at different heights, where a line of it starts or ends: the next group
                // starts from no one winding. It is taken in with this one, which then is searched again as one.
                reach = MathF.Max(reach, _rights[_members[i]]);
                continue;
            }

            _groups[_groupCount] = start;
            _entries[_groupCount++] = winding;
            overlaps |= found;
            if (float.IsNaN(net))
                break;

            // The span between two groups is wider than a pixel: whatever its winding, each group weighs it against its own.
            winding += net;
            start = i;
            if (i < _count)
                reach = _rights[_members[i]];
        }

        _groups[_groupCount] = _count;
        _grouped = true;
        return overlaps;
    }

    /// <summary>
    ///     Whether the row is clean at a glance, once <see cref="Overlaps" /> has put its lines in order by left: every line
    ///     crosses the whole row, they are in the same order at its top and at its bottom, so none crosses another, and the
    ///     winding from the left takes only 0 and one other value, which no fill rule can wind wrong.
    /// </summary>
    /// <remarks>
    ///     The order is checked on the side array the search sorts, never on the rasterizer's own lines: a clean row is drawn
    ///     from them in the order they came, so a scene with no overlap stays the same, byte for byte.
    /// </remarks>
    public readonly bool Untangled(int y)
    {
        var (top, bottom, winding, other) = (float.NegativeInfinity, float.NegativeInfinity, 0f, 0f);
        for (var i = 0; i < _count; i++)
        {
            ref readonly var segment = ref _segments[_members[i]];
            if (!Spans(segment, y) || segment.X < top || segment.XBottom < bottom)
                return false;
            (top, bottom) = (segment.X, segment.XBottom);
            winding += segment.Winding;
            if (winding == 0)
                continue;
            if (other == 0)
                other = winding;
            else if (winding != other)
                return false;
        }

        return true;
    }
}
