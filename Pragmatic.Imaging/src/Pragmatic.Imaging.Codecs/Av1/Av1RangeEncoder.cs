// Follows rav1e (BSD-2-Clause, Copyright (c) 2017-2023 the rav1e contributors): see THIRD-PARTY-NOTICES.md.
using System.Buffers;
using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     The multi-symbol arithmetic encoder of AV1 (section 8.2 of the specification, the inverse of its decoder), with the
///     adaptation of each CDF after its symbol.
/// </summary>
/// <remarks>
///     A CDF is held as rav1e holds it: <c>32768 - cdf</c> for each symbol but the last, and in the last cell the count of
///     symbols it has coded, which sets its adaptation rate. A CDF of <c>n</c> symbols is <c>n</c> cells long.
/// </remarks>
internal sealed class Av1RangeEncoder : IAv1SymbolSink
{
    private const int ProbabilityShift = 6;
    private const int MinimumProbability = 4;

    private const int FirstPrecarry = 4096;

    // A 16-bit cell per output byte, before carries propagate; from the shared array pool, given back by Release.
    private ushort[] _precarry = [];
    private int _length;
    private uint _low;
    private ushort _range;
    private short _count;

    /// <summary>The state of a tile's start: no bytes, the full range.</summary>
    public void Reset()
    {
        if (_precarry.Length == 0)
            _precarry = ArrayPool<ushort>.Shared.Rent(FirstPrecarry);
        _length = 0;
        _low = 0;
        _range = 0x8000;
        _count = -9;
    }

    /// <summary>Gives the output buffer back to the pool.</summary>
    public void Release()
    {
        if (_precarry.Length > 0)
            ArrayPool<ushort>.Shared.Return(_precarry);
        _precarry = [];
    }

    /// <summary>Codes symbol <paramref name="symbol" /> of <paramref name="cdf" />, then adapts the CDF to it.</summary>
    public void Symbol(int symbol, Span<ushort> cdf)
    {
        var fl = symbol > 0 ? cdf[symbol - 1] : (ushort)32768;
        var fh = cdf[symbol];
        Store(fl, fh, cdf.Length - symbol);
        Adapt(cdf, symbol);
    }

    /// <summary>Codes a bit of even odds: the literal bits of the specification's <c>L(n)</c> inside a tile.</summary>
    public void Bit(int bit) => Store(bit == 0 ? (ushort)32768 : (ushort)16384, bit == 0 ? (ushort)16384 : (ushort)0, 2 - bit);

    /// <summary>Codes <paramref name="bits" /> bits of <paramref name="value" />, the most significant first.</summary>
    public void Literal(int bits, uint value)
    {
        for (var bit = bits - 1; bit >= 0; bit--)
            Bit((int)((value >> bit) & 1));
    }

    /// <summary>The Exp-Golomb code of <paramref name="level" />, which the specification reads with <c>read_golomb</c>.</summary>
    public void Golomb(uint level)
    {
        var x = level + 1;
        var length = 32 - BitOperations.LeadingZeroCount(x);
        for (var i = 0; i < length - 1; i++)
            Bit(0);
        for (var i = length - 1; i >= 0; i--)
            Bit((int)((x >> i) & 1));
    }

    /// <summary>
    ///     Flushes the state to the fewest bytes that decode every symbol whatever follows them, and returns how many;
    ///     <see cref="WriteTo" /> gives them.
    /// </summary>
    public int Finish()
    {
        var c = (int)_count;
        var s = 10 + c;
        const uint Mask = 0x3FFF;
        var e = ((_low + Mask) & ~Mask) | (Mask + 1);
        if (s > 0)
        {
            var n = (1u << (c + 16)) - 1;
            do
            {
                Push((ushort)(e >> (c + 16)));
                e &= n;
                s -= 8;
                c -= 8;
                n >>= 8;
            }
            while (s > 0);
        }

        return _length;
    }

    /// <summary>The bytes <see cref="Finish" /> counted, each carry propagated, into <paramref name="output" />.</summary>
    public void WriteTo(Span<byte> output)
    {
        output = output[.._length];
        uint carry = 0;
        for (var offset = _length - 1; offset >= 0; offset--)
        {
            carry += _precarry[offset];
            output[offset] = (byte)carry;
            carry >>= 8;
        }
    }

    private void Store(ushort fl, ushort fh, int symbolsFromHere)
    {
        uint r = _range;
        var u = fl >= 32768
            ? r
            : (((r >> 8) * ((uint)fl >> ProbabilityShift)) >> (7 - ProbabilityShift)) + MinimumProbability * (uint)symbolsFromHere;
        var v = (((r >> 8) * ((uint)fh >> ProbabilityShift)) >> (7 - ProbabilityShift)) + MinimumProbability * (uint)(symbolsFromHere - 1);
        var low = r - u + _low;
        var newRange = (ushort)(u - v);

        var c = (int)_count;
        var d = BitOperations.LeadingZeroCount((uint)newRange) - 16;
        var s = c + d;
        if (s >= 0)
        {
            c += 16;
            var m = (1u << c) - 1;
            if (s >= 8)
            {
                Push((ushort)(low >> c));
                low &= m;
                c -= 8;
                m >>= 8;
            }

            Push((ushort)(low >> c));
            s = c + d - 24;
            low &= m;
        }

        _low = low << d;
        _range = (ushort)(newRange << d);
        _count = (short)s;
    }

    private static void Adapt(Span<ushort> cdf, int symbol)
    {
        var symbols = cdf.Length;
        var rate = 3 + Math.Min(symbols >> 1, 2) + (cdf[^1] >> 4);
        cdf[^1] = (ushort)(cdf[^1] + 1 - (cdf[^1] >> 5));
        for (var i = 0; i < symbols - 1; i++)
        {
            if (i >= symbol)
                cdf[i] = (ushort)(cdf[i] - (cdf[i] >> rate));
            else
                cdf[i] = (ushort)(cdf[i] + ((32768 - cdf[i]) >> rate));
        }
    }

    private void Push(ushort value)
    {
        if (_length == _precarry.Length)
        {
            var larger = ArrayPool<ushort>.Shared.Rent(_length * 2);
            _precarry.AsSpan(0, _length).CopyTo(larger);
            ArrayPool<ushort>.Shared.Return(_precarry);
            _precarry = larger;
        }

        _precarry[_length++] = value;
    }
}
