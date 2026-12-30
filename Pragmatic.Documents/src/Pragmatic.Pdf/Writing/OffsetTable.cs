using System.Buffers;

namespace Pragmatic.Pdf.Writing;

/// <summary>
///     Where each object of a file being written is, by object number: a list of longs whose array comes from the shared
///     pool and goes back to it when the file is done. A tagged document has an object per table cell, tens of thousands,
///     and a list growing by doubling to that size allocates its array many times over, on the large object heap.
/// </summary>
internal sealed class OffsetTable : IDisposable
{
    private long[] _items = ArrayPool<long>.Shared.Rent(256);

    public int Count { get; private set; }

    public long this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)Count, nameof(index));
            return _items[index];
        }
        set
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)Count, nameof(index));
            _items[index] = value;
        }
    }

    public void Add(long value)
    {
        if (Count == _items.Length)
        {
            var larger = ArrayPool<long>.Shared.Rent(_items.Length * 2);
            _items.AsSpan(0, Count).CopyTo(larger);
            ArrayPool<long>.Shared.Return(_items);
            _items = larger;
        }

        _items[Count++] = value;
    }

    public void Dispose()
    {
        var items = _items;
        _items = [];
        Count = 0;
        if (items.Length > 0)
            ArrayPool<long>.Shared.Return(items);
    }
}
