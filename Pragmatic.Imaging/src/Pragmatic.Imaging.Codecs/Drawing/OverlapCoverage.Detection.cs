namespace Pragmatic.Imaging.Codecs.Drawing;

// The search for overlaps in a row: the groups decided at a glance, and the slabs of Analyse for the rest.
internal partial struct OverlapCoverage
{
    // The common groups decided without slabs: one line crossing the whole row, the two sides of a stroke over the same heights
    // of it, or the chains of Chains. Anything else goes to Analyse.
    private bool Group(ReadOnlySpan<int> members, int y, float entry, out float net)
    {
        if (members.Length == 1)
        {
            ref readonly var only = ref _segments[members[0]];
            if (Spans(only, y))
            {
                // What it leaves to its right reaches the next group, where Overlaps weighs it.
                net = only.Winding;
                return false;
            }
        }
        else if (members.Length == 2 && entry == 0)
        {
            ref readonly var a = ref _segments[members[0]];
            ref readonly var b = ref _segments[members[1]];
            if (a.Winding != b.Winding && a.Top == b.Top && a.Bottom == b.Bottom)
            {
                net = 0;
                return Cross(a, b);
            }
        }

        return !Chains(members, y, entry, out net) && Analyse(members, y, entry, out net);
    }

    private static bool Spans(in RowSegment segment, int y) => segment.Top == y && segment.Bottom == y + 1;

    // A group that is one side of a shape, or, from a winding of 0, its two sides apart: the lines of each winding follow one
    // another down the row without sharing a height, and every line of one lies left of every line of the other. Each slab
    // then holds at most one line of each, in that order, and the winding goes 0, w, 0: nothing overlaps. False when the
    // group is not of that form, and Analyse decides.
    private bool Chains(ReadOnlySpan<int> members, int y, float entry, out float net)
    {
        net = float.NaN;
        if (members.Length > Few)
            return false;

        Span<int> first = stackalloc int[members.Length];
        Span<int> second = stackalloc int[members.Length];
        var sign = _segments[members[0]].Winding;
        var (firsts, seconds) = (0, 0);
        foreach (var member in members)
        {
            if (_segments[member].Winding == sign)
                first[firsts++] = member;
            else
                second[seconds++] = member;
        }

        if (!Chain(first[..firsts], out var top, out var bottom))
            return false;
        if (seconds == 0)
        {
            if (!(top - y <= Slack && y + 1 - bottom <= Slack))
                return false;
            net = sign;
            return true;
        }

        if (entry != 0 || !Chain(second[..seconds], out var otherTop, out var otherBottom))
            return false;
        if (!(MathF.Abs(top - otherTop) <= Slack && MathF.Abs(bottom - otherBottom) <= Slack))
            return false;
        if (!(Apart(first[..firsts], second[..seconds]) || Apart(second[..seconds], first[..firsts])))
            return false;
        net = 0;
        return true;
    }

    // Whether the lines follow one another down the row, each starting where the one above ends; and from where to where.
    private readonly bool Chain(Span<int> lines, out float top, out float bottom)
    {
        for (var i = 1; i < lines.Length; i++)
        {
            var line = lines[i];
            var key = _segments[line].Top;
            var j = i - 1;
            for (; j >= 0 && _segments[lines[j]].Top > key; j--)
                lines[j + 1] = lines[j];
            lines[j + 1] = line;
        }

        top = _segments[lines[0]].Top;
        bottom = _segments[lines[0]].Bottom;
        for (var i = 1; i < lines.Length; i++)
        {
            ref readonly var segment = ref _segments[lines[i]];
            if (!(MathF.Abs(segment.Top - bottom) <= Slack))
                return false;
            bottom = segment.Bottom;
        }

        return true;
    }

    private readonly bool Apart(ReadOnlySpan<int> left, ReadOnlySpan<int> right)
    {
        var reach = float.NegativeInfinity;
        foreach (var line in left)
            reach = MathF.Max(reach, _rights[line]);
        foreach (var line in right)
        {
            if (!(_lefts[line] > reach + Slack))
                return false;
        }

        return true;
    }

    // Whether the lines of a group overlap, starting from the winding to their left; and the winding the group adds, or NaN
    // when it adds different amounts at different heights. Two lines that cross inside a slab overlap; otherwise each slab is
    // a run of spans, one winding each, and the group overlaps where two spans that can share a pixel, in one slab or in two,
    // have windings the accumulation cannot tell apart (Clash).
    private bool Analyse(ReadOnlySpan<int> members, int y, float entry, out float net)
    {
        net = float.NaN;
        var constant = true;
        var overlaps = false;
        _spanCount = 0;
        var stops = Stops(members, y, false);
        for (var s = 0; s + 1 < stops.Length; s++)
        {
            // Where one line ends and the next starts, the two ends can differ by a rounding of the float: the sliver between
            // them holds both, wound twice, over an area too small to show.
            var (top, bottom) = (stops[s], stops[s + 1]);
            if (!(bottom - top > Slack))
                continue;

            var count = Ordered(members, 0.5f * (top + bottom));
            var winding = entry;
            var (aboveX, belowX) = (float.NegativeInfinity, float.NegativeInfinity);
            var from = int.MinValue;
            for (var i = 0; i < count; i++)
            {
                ref readonly var segment = ref _segments[_order[i]];
                var (xTop, xBottom) = (segment.At(top), segment.At(bottom));
                overlaps |= xTop < aboveX - Slack || xBottom < belowX - Slack;
                (aboveX, belowX) = (xTop, xBottom);
                if (i == 0 || _keys[i] - _keys[i - 1] > Slack)
                    AddSpan(winding, from, (int)MathF.Ceiling(MathF.Max(xTop, xBottom)) - 1);
                winding += segment.Winding;
                from = (int)MathF.Floor(MathF.Min(xTop, xBottom));
            }

            AddSpan(winding, from, int.MaxValue);
            var added = winding - entry;
            if (float.IsNaN(net))
                net = added;
            else if (added != net)
                constant = false;
        }

        if (!constant || float.IsNaN(net))
            net = float.NaN;
        return overlaps || Clash();
    }

    // A span of one winding in a slab, over the pixel columns from first to last that it can reach.
    private void AddSpan(float winding, int first, int last)
    {
        if (_spanCount == _spanWindings.Length)
        {
            Array.Resize(ref _spanWindings, 2 * _spanCount);
            Array.Resize(ref _spanFirsts, 2 * _spanCount);
            Array.Resize(ref _spanLasts, 2 * _spanCount);
        }

        (_spanWindings[_spanCount], _spanFirsts[_spanCount], _spanLasts[_spanCount]) = (winding, first, last);
        _spanCount++;
    }

    // Whether two spans that can share a pixel have windings whose sum the rule turns into the wrong area. The accumulation
    // winds the sum of a pixel's areas, |s| capped at 1 under non-zero and folded about the odd numbers under even-odd. That
    // is the area the rule covers while no winding in the pixel is of the other sign, and no winding of 2 or more lies beside
    // a 0, under non-zero; under even-odd while all the pixel's windings are within 1 of one another. Both are conditions
    // on pairs of windings.
    private readonly bool Clash()
    {
        for (var a = 0; a < _spanCount; a++)
        {
            var wa = _spanWindings[a];
            for (var b = a + 1; b < _spanCount; b++)
            {
                var wb = _spanWindings[b];
                if (wa == wb || _spanFirsts[a] > _spanLasts[b] || _spanFirsts[b] > _spanLasts[a])
                    continue;
                if (_rule == FillRule.NonZero
                        ? wa * wb < 0 || (wa == 0 && MathF.Abs(wb) >= 2) || (wb == 0 && MathF.Abs(wa) >= 2)
                        : MathF.Abs(wa - wb) >= 2)
                    return true;
            }
        }

        return false;
    }

    // Two lines of opposite windings, the shape between them: they overlap only where they cross, which turns it inside out.
    private static bool Cross(in RowSegment a, in RowSegment b)
    {
        var from = MathF.Max(a.Top, b.Top);
        var to = MathF.Min(a.Bottom, b.Bottom);
        if (!(to - from > Slack))
            return false;
        var before = a.At(from) - b.At(from);
        var after = a.At(to) - b.At(to);
        return (before < -Slack && after > Slack) || (before > Slack && after < -Slack);
    }

    private void SortByLeft()
    {
        if (_count > Few)
        {
            for (var i = 0; i < _count; i++)
                _keys[i] = _lefts[_members[i]];
            _keys.AsSpan(0, _count).Sort(_members.AsSpan(0, _count));
            return;
        }

        for (var i = 1; i < _count; i++)
        {
            var member = _members[i];
            var key = _lefts[member];
            var j = i - 1;
            for (; j >= 0 && _lefts[_members[j]] > key; j--)
                _members[j + 1] = _members[j];
            _members[j + 1] = member;
        }
    }
}
