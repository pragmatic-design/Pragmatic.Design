// Follows rav1e (BSD-2-Clause, Copyright (c) 2017-2023 the rav1e contributors): see THIRD-PARTY-NOTICES.md.
using System.Buffers;
using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     A tile's symbols kept to be written later, as rav1e's <c>WriterRecorder</c> keeps them: each as the range encoder
///     will code it, its CDF adapted now as the range encoder would adapt it. A tile is coded before its loop filters are
///     chosen, but a superblock's restoration coefficients come before its first symbol and its CDEF index after the first
///     block that codes coefficients, so the symbols wait for those choices (<see cref="Av1RangeEncoder.Replay" />).
/// </summary>
/// <remarks>
///     The record is split by superblock: where each one starts, and where its CDEF index goes, or -1 when every block of
///     it is skipped and it has none. Its buffers come from the shared array pool, given back by <see cref="Release" />.
/// </remarks>
internal sealed class Av1SymbolRecord : IAv1SymbolSink
{
    private const int FirstEntries = 1 << 14;
    private const int FirstSuperblocks = 64;

    private ulong[] _entries = [];
    private int[] _starts = [];
    private int[] _cdefs = [];
    private int _count;

    // The sizes the last frame grew the buffers to. A record that starts small and doubles gives each smaller buffer back
    // on the thread its tile ran on, which the next frame's tile may not run on: the pool then allocates it again.
    private int _entriesWanted = FirstEntries;
    private int _superblocksWanted = FirstSuperblocks;

    /// <summary>How many superblocks the record holds.</summary>
    public int Superblocks { get; private set; }

    /// <summary>An empty record, for a tile's start.</summary>
    public void Reset()
    {
        if (_entries.Length == 0)
        {
            _entries = ArrayPool<ulong>.Shared.Rent(_entriesWanted);
            _starts = ArrayPool<int>.Shared.Rent(_superblocksWanted);
            _cdefs = ArrayPool<int>.Shared.Rent(_superblocksWanted);
        }

        _count = 0;
        Superblocks = 0;
    }

    /// <summary>Gives the buffers back to the pool.</summary>
    public void Release()
    {
        if (_entries.Length == 0)
            return;
        _entriesWanted = _entries.Length;
        _superblocksWanted = _starts.Length;
        ArrayPool<ulong>.Shared.Return(_entries);
        ArrayPool<int>.Shared.Return(_starts);
        ArrayPool<int>.Shared.Return(_cdefs);
        _entries = [];
        _starts = [];
        _cdefs = [];
    }

    /// <summary>Starts the next superblock: what is recorded from here on is its own.</summary>
    public void BeginSuperblock()
    {
        if (Superblocks == _starts.Length)
        {
            _starts = Grow(_starts);
            _cdefs = Grow(_cdefs);
        }

        _starts[Superblocks] = _count;
        _cdefs[Superblocks] = -1;
        Superblocks++;
    }

    public void Symbol(int symbol, Span<ushort> cdf)
    {
        var fl = symbol > 0 ? cdf[symbol - 1] : (ushort)32768;
        Add(fl, cdf[symbol], cdf.Length - symbol);
        Av1RangeEncoder.Adapt(cdf, symbol);
    }

    public void Bit(int bit) => Add(bit == 0 ? (ushort)32768 : (ushort)16384, bit == 0 ? (ushort)16384 : (ushort)0, 2 - bit);

    public void Golomb(uint value)
    {
        var x = value + 1;
        var length = 32 - BitOperations.LeadingZeroCount(x);
        for (var i = 0; i < length - 1; i++)
            Bit(0);
        for (var i = length - 1; i >= 0; i--)
            Bit((int)((x >> i) & 1));
    }

    /// <summary>
    ///     A block that codes coefficients has written its segment: the first in its superblock is where the CDEF index
    ///     goes (<c>read_cdef</c>).
    /// </summary>
    public void CdefPoint()
    {
        if (_cdefs[Superblocks - 1] < 0)
            _cdefs[Superblocks - 1] = _count;
    }

    /// <summary>Whether superblock <paramref name="superblock" /> codes a CDEF index: whether any of its blocks codes coefficients.</summary>
    public bool HasCdef(int superblock) => _cdefs[superblock] >= 0;

    /// <summary>The symbols of <paramref name="superblock" /> before its CDEF index, or all of them when it has none.</summary>
    public ReadOnlySpan<ulong> BeforeCdef(int superblock)
    {
        var start = _starts[superblock];
        var end = HasCdef(superblock) ? _cdefs[superblock] : End(superblock);
        return _entries.AsSpan(start, end - start);
    }

    /// <summary>The symbols of <paramref name="superblock" /> after its CDEF index; none when it has no index.</summary>
    public ReadOnlySpan<ulong> AfterCdef(int superblock)
    {
        if (!HasCdef(superblock))
            return [];
        var start = _cdefs[superblock];
        return _entries.AsSpan(start, End(superblock) - start);
    }

    private int End(int superblock) => superblock + 1 < Superblocks ? _starts[superblock + 1] : _count;

    // A symbol as the range encoder's store takes it: the two cumulative probabilities and how many symbols, counting
    // this one, the CDF has from here to its end.
    private void Add(ushort fl, ushort fh, int symbolsFromHere)
    {
        if (_count == _entries.Length)
            _entries = Grow(_entries);
        _entries[_count++] = fl | ((ulong)fh << 16) | ((ulong)symbolsFromHere << 32);
    }

    private static T[] Grow<T>(T[] array)
    {
        var larger = ArrayPool<T>.Shared.Rent(array.Length * 2);
        array.AsSpan().CopyTo(larger);
        ArrayPool<T>.Shared.Return(array);
        return larger;
    }
}
