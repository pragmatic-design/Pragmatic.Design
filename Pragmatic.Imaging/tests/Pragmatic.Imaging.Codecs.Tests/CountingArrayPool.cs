using System.Buffers;
using System.Runtime.CompilerServices;

namespace Pragmatic.Imaging.Codecs.Tests;

/// <summary>
///     A pool that hands out fresh arrays and keeps count: the bytes asked for and not yet returned, and the most of them at once.
///     What a decoder holds is then read from what it asked for, not from what the shared pool happened to round it up to.
/// </summary>
internal sealed class CountingArrayPool : ArrayPool<byte>
{
    private readonly ConditionalWeakTable<byte[], StrongBox<int>> _asked = [];
    private long _outstanding;

    /// <summary>The most bytes asked for and not returned at any one time.</summary>
    public long Peak { get; private set; }

    /// <summary>Bytes asked for and not returned now.</summary>
    public long Outstanding => _outstanding;

    public override byte[] Rent(int minimumLength)
    {
        var array = new byte[minimumLength];
        _asked.Add(array, new StrongBox<int>(minimumLength));
        _outstanding += minimumLength;
        Peak = Math.Max(Peak, _outstanding);
        return array;
    }

    public override void Return(byte[] array, bool clearArray = false)
    {
        if (!_asked.TryGetValue(array, out var asked))
            throw new InvalidOperationException("An array this pool did not rent was returned to it.");
        _asked.Remove(array);
        _outstanding -= asked.Value;
    }
}
