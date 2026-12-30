namespace Pragmatic.Imaging.Codecs.Drawing;

// A row cut into slabs: where they start and stop, the lines of a slab in order along it, and the exact area drawn from
// them in a row that overlaps.
internal partial struct OverlapCoverage
{
    /// <summary>
    ///     Adds to <paramref name="accumulation" /> the exact area <paramref name="rule" /> covers in row <paramref name="y" />:
    ///     a sum of 0 to 1 a pixel, to be wound by the non-zero rule. Call it after <see cref="Overlaps" /> said true.
    /// </summary>
    public void DepositUnion(int y, int width, FillRule rule, float[] accumulation, ref int left, ref int right)
    {
        if (_abandoned)
        {
            Sampled(_members.AsSpan(0, _count), y, 0, width, rule, accumulation, ref left, ref right);
            return;
        }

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
        // Two lines can cross at every pair, and each slab sorts the group: past what a group may spend, it is sampled.
        if ((long)stops.Length * members.Length > WorkPerGroup)
        {
            Sampled(members, y, entry, width, rule, accumulation, ref left, ref right);
            return;
        }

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
                CoverageRasterizer.Deposit(top, bottom, segment.At(top), segment.At(bottom), covers ? 1f : -1f, width, accumulation, ref left,
                    ref right);
            }
        }
    }

    // The area the rule covers, sampled on Bands lines across the row: on each, the lines in order along it, and where the rule
    // starts or stops covering, a vertical edge a band high. Each band is closed, its edges in pairs, so what the sampling
    // misses stays within the band: a line that slants across a band is taken where it crosses the band's middle, and one
    // that starts and ends inside a band without reaching its middle is not seen. Bands sorts of the lines, not one at every
    // end and crossing.
    private void Sampled(ReadOnlySpan<int> members, int y, float entry, int width, FillRule rule, float[] accumulation, ref int left,
        ref int right)
    {
        for (var k = 0; k < Bands; k++)
        {
            var (top, bottom) = (y + (float)k / Bands, y + (float)(k + 1) / Bands);
            var count = Ordered(members, 0.5f * (top + bottom));
            var winding = entry;
            var covered = Covers(winding, rule);
            for (var i = 0; i < count; i++)
            {
                winding += _segments[_order[i]].Winding;
                var covers = Covers(winding, rule);
                if (covers == covered)
                    continue;
                covered = covers;
                CoverageRasterizer.Deposit(top, bottom, _keys[i], _keys[i], covers ? 1f : -1f, width, accumulation, ref left, ref right);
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
            _stops = new float[Math.Max(capacity, 2 * _stops.Length)];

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
