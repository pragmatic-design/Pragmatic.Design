namespace Pragmatic.Imaging.Codecs.Drawing;

// The search, among the spans Analyse laid down, for two that can share a pixel with windings the rule winds wrong.
internal partial struct OverlapCoverage
{
    // Whether two spans that can share a pixel have windings whose sum the rule turns into the wrong area. The accumulation
    // winds the sum of a pixel's areas, |s| capped at 1 under non-zero and folded about the odd numbers under even-odd. That
    // is the area the rule covers while no winding in the pixel is of the other sign, and no winding of 2 or more lies beside
    // a 0, under non-zero; under even-odd while all the pixel's windings are within 1 of one another. Both are conditions
    // on pairs of windings, and on nothing else of the spans: so the spans are swept by their first column, and each is
    // weighed against the windings of those before it still open at that column, not against each of them. Every slab
    // starts with a span from the left edge, and those all share their columns: pair by pair, a row cut into many slabs
    // took the square of their number.
    private bool Clash()
    {
        var count = _spanCount;
        var order = _spanOrder.AsSpan(0, count);
        if (count > Few)
        {
            var keys = _spanKeys.AsSpan(0, count);
            for (var i = 0; i < count; i++)
                (order[i], keys[i]) = (i, _spanFirsts[i]);
            keys.Sort(order);
        }
        else
        {
            for (var i = 0; i < count; i++)
            {
                var (span, first) = (i, _spanFirsts[i]);
                var j = i - 1;
                for (; j >= 0 && _spanFirsts[order[j]] > first; j--)
                    order[j + 1] = order[j];
                order[j + 1] = span;
            }
        }

        _open.Reset(_rule, count);
        for (var start = 0; start < count;)
        {
            var first = _spanFirsts[order[start]];
            var end = start + 1;
            while (end < count && _spanFirsts[order[end]] == first)
                end++;

            // A span that reaches no column, its last before its first, sits on the edge between two columns: it shares a
            // pixel with a span that starts left of it and reaches past it, never with one that starts where it does.
            for (var k = start; k < end; k++)
            {
                var span = order[k];
                if (_spanLasts[span] < first && _open.Clashes(_spanWindings[span], first))
                    return true;
            }

            // The others share a column with every open span, those that start at the same column among them.
            for (var k = start; k < end; k++)
            {
                var span = order[k];
                if (_spanLasts[span] < first)
                    continue;
                if (_open.Clashes(_spanWindings[span], first))
                    return true;
                _open.Add(_spanWindings[span], _spanLasts[span]);
            }

            start = end;
        }

        return false;
    }
}
