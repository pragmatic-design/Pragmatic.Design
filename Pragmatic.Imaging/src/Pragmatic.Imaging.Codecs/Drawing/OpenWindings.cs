namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     The windings of the spans a sweep along a row has opened, by their first column, for <see cref="OverlapCoverage" />:
///     enough of them to say whether a span starting at a column shares a pixel with one whose winding the fill rule cannot
///     tell from its own. A span is open at a column while its last column is not left of it.
/// </summary>
/// <remarks>
///     Under non-zero a winding clashes with one of the other sign, and 0 with one of 2 or more: the furthest last column of
///     each kind of winding is all that takes. Under even-odd a winding clashes with one 2 or more away from it, so the
///     greatest and the least open winding: two heaps, the least kept as the greatest of the negated windings.
/// </remarks>
internal struct OpenWindings
{
    private FillRule _rule;
    private long _negative;
    private long _positive;
    private long _zero;
    private long _steep;
    private WindingHeap _greatest;
    private WindingHeap _least;

    /// <summary>Closes every span, for a sweep of at most <paramref name="capacity" /> spans under <paramref name="rule" />.</summary>
    public void Reset(FillRule rule, int capacity)
    {
        _rule = rule;
        // Below any column, the left edge's int.MinValue included: no span of that kind is open.
        (_negative, _positive, _zero, _steep) = (long.MinValue, long.MinValue, long.MinValue, long.MinValue);
        if (rule == FillRule.EvenOdd)
        {
            _greatest.Reset(capacity);
            _least.Reset(capacity);
        }
    }

    /// <summary>Whether a span of <paramref name="winding" /> from <paramref name="column" /> clashes with an open one.</summary>
    public bool Clashes(float winding, int column)
    {
        if (_rule == FillRule.NonZero)
        {
            return winding switch
            {
                > 0 => _negative >= column || (winding >= 2 && _zero >= column),
                < 0 => _positive >= column || (winding <= -2 && _zero >= column),
                _ => _steep >= column,
            };
        }

        var greatest = _greatest.GreatestReaching(column);
        if (greatest >= winding + 2)
            return true;
        var least = -_least.GreatestReaching(column);
        return least <= winding - 2;
    }

    /// <summary>Opens a span of <paramref name="winding" /> that reaches column <paramref name="last" />.</summary>
    public void Add(float winding, int last)
    {
        if (_rule == FillRule.NonZero)
        {
            if (winding > 0)
                _positive = Math.Max(_positive, last);
            else if (winding < 0)
                _negative = Math.Max(_negative, last);
            else
                _zero = Math.Max(_zero, last);
            if (MathF.Abs(winding) >= 2)
                _steep = Math.Max(_steep, last);
            return;
        }

        _greatest.Push(winding, last);
        _least.Push(-winding, last);
    }
}
