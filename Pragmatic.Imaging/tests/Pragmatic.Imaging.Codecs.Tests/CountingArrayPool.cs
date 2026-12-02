using System.Buffers;
using System.Runtime.CompilerServices;

namespace Pragmatic.Imaging.Codecs.Tests;

/// <summary>
///     A pool that hands out fresh arrays and keeps count: the bytes asked for and not yet returned, and the most of them at once.
///     What a codec holds is then read from what it asked for, not from what the shared pool happened to round it up to.
/// </summary>
/// <param name="fill">What every rented array holds, as the bytes an earlier user left in a pooled array would.</param>
internal sealed class CountingArrayPool<T>(T fill = default!) : ArrayPool<T>
{
    private readonly ConditionalWeakTable<T[], StrongBox<long>> _asked = [];
    private long _outstanding;

    /// <summary>The most bytes asked for and not returned at any one time.</summary>
    public long Peak { get; private set; }

    /// <summary>Bytes asked for and not returned now.</summary>
    public long Outstanding => _outstanding;

    public override T[] Rent(int minimumLength)
    {
        var array = new T[minimumLength];
        Array.Fill(array, fill);
        var bytes = (long)minimumLength * Unsafe.SizeOf<T>();
        _asked.Add(array, new StrongBox<long>(bytes));
        _outstanding += bytes;
        Peak = Math.Max(Peak, _outstanding);
        return array;
    }

    public override void Return(T[] array, bool clearArray = false)
    {
        if (!_asked.TryGetValue(array, out var asked))
            throw new InvalidOperationException("An array this pool did not rent was returned to it.");
        _asked.Remove(array);
        _outstanding -= asked.Value;
    }
}
