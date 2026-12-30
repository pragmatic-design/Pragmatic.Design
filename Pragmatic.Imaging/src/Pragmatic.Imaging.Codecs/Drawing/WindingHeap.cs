namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     Windings with the last pixel column of the span each came from, the greatest on top, for <see cref="OpenWindings" />:
///     the top is dropped once the sweep has passed its column, and the next greatest comes up. The arrays are kept from one
///     fill to the next.
/// </summary>
internal struct WindingHeap
{
    private float[] _values;
    private int[] _lasts;
    private int _count;

    /// <summary>Empties the heap, with room for <paramref name="capacity" /> entries.</summary>
    public void Reset(int capacity)
    {
        if (_values is null || _values.Length < capacity)
            (_values, _lasts) = (new float[capacity], new int[capacity]);
        _count = 0;
    }

    public void Push(float value, int last)
    {
        var i = _count++;
        while (i > 0)
        {
            var parent = (i - 1) / 2;
            if (!(_values[parent] < value))
                break;
            (_values[i], _lasts[i]) = (_values[parent], _lasts[parent]);
            i = parent;
        }

        (_values[i], _lasts[i]) = (value, last);
    }

    /// <summary>
    ///     The greatest value whose span reaches <paramref name="column" />, or NaN when none does. The sweep's columns only
    ///     grow, so what it drops on the way is never asked for again.
    /// </summary>
    public float GreatestReaching(int column)
    {
        while (_count > 0 && _lasts[0] < column)
            Pop();
        return _count > 0 ? _values[0] : float.NaN;
    }

    private void Pop()
    {
        var (value, last) = (_values[--_count], _lasts[_count]);
        var i = 0;
        while (true)
        {
            var child = 2 * i + 1;
            if (child >= _count)
                break;
            if (child + 1 < _count && _values[child + 1] > _values[child])
                child++;
            if (!(_values[child] > value))
                break;
            (_values[i], _lasts[i]) = (_values[child], _lasts[child]);
            i = child;
        }

        if (_count > 0)
            (_values[i], _lasts[i]) = (value, last);
    }
}
