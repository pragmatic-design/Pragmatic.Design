// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     The multi-symbol arithmetic decoder of a tile (section 8.2), libaom's <c>od_ec_dec</c> with its 32-bit window,
///     and the CDF adaptation of <c>aom_read_symbol</c>. A CDF here is libaom's: <c>n</c> inverse cumulative
///     probabilities, the last zero, then the adaptation count.
/// </summary>
internal sealed class Av1SymbolDecoder
{
    private const int WindowSize = 32;
    private const int LotsOfBits = 0x4000;

    private byte[] _buffer = [];
    private int _start;
    private int _position;
    private int _end;
    private int _tellOffset;
    private uint _dif;
    private uint _range;
    private int _count;
    private bool _allowUpdate;

    /// <summary>Starts decoding <paramref name="length" /> bytes of <paramref name="buffer" /> at <paramref name="start" />.</summary>
    public void Init(byte[] buffer, int start, int length, bool allowUpdateCdf)
    {
        if (length == 0)
            throw new ImageDecodeException("An AV1 tile is empty.");
        _buffer = buffer;
        _start = start;
        _position = start;
        _end = start + length;
        _tellOffset = 10 - (WindowSize - 8);
        _dif = (1u << (WindowSize - 1)) - 1;
        _range = 0x8000;
        _count = -15;
        _allowUpdate = allowUpdateCdf;
        Refill();
    }

    /// <summary>Decodes a symbol of <paramref name="symbols" /> from <paramref name="cdf" />, then adapts it.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Symbol(Span<ushort> cdf, int symbols)
    {
        var symbol = DecodeCdf(cdf, symbols);
        if (_allowUpdate)
            Adapt(cdf, symbol, symbols);
        return symbol;
    }

    /// <summary>
    ///     Decodes a symbol from an inverse CDF that is not adapted, libaom's <c>aom_read_cdf</c>: the partition read at a
    ///     frame's edge gathers one from the partition CDF.
    /// </summary>
    public int Decode(ReadOnlySpan<ushort> icdf, int symbols) => DecodeCdf(icdf, symbols);

    /// <summary>A symbol of a two-symbol CDF, as a flag.</summary>
    public bool Flag(Span<ushort> cdf) => Symbol(cdf, 2) != 0;

    /// <summary>An equiprobable bit, libaom's <c>aom_read_bit</c>.</summary>
    public int Bit() => DecodeBool(16384);

    /// <summary><paramref name="bits" /> equiprobable bits, most significant first.</summary>
    public int Literal(int bits)
    {
        var value = 0;
        for (var bit = bits - 1; bit >= 0; bit--)
            value |= Bit() << bit;
        return value;
    }

    /// <summary>The bits consumed so far, libaom's <c>od_ec_dec_tell</c>.</summary>
    public int Tell => (_position - _start) * 8 - _count + _tellOffset;

    /// <summary>Whether the decoder has read past the tile's bytes.</summary>
    public bool HasOverflowed => (Tell + 7) >> 3 > _end - _start;

    /// <summary>
    ///     libaom's <c>check_trailing_bits_after_symbol_coder</c>: the tile ends with a one bit after the last symbol,
    ///     then zeros.
    /// </summary>
    public bool TrailingBitsAreValid()
    {
        if (HasOverflowed)
            return false;
        var bits = Tell;
        var bytes = (bits + 7) >> 3;
        var last = _buffer[_start + bytes - 1];
        var pattern = 128 >> ((bits - 1) & 7);
        if ((last & (2 * pattern - 1)) != pattern)
            return false;
        return _buffer.AsSpan(_start + bytes, _end - _start - bytes).IndexOfAnyExcept((byte)0) < 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int DecodeCdf(ReadOnlySpan<ushort> icdf, int symbols)
    {
        var dif = _dif;
        var r = _range;
        var n = symbols - 1;
        var c = dif >> (WindowSize - 16);
        uint u;
        var v = r;
        var symbol = -1;
        do
        {
            u = v;
            v = ((r >> 8) * (uint)(icdf[++symbol] >> 6)) >> 1;
            v += (uint)(4 * (n - symbol));
        } while (c < v);

        r = u - v;
        dif -= v << (WindowSize - 16);
        Normalize(dif, r);
        return symbol;
    }

    private int DecodeBool(uint probability)
    {
        var dif = _dif;
        var r = _range;
        var v = (((r >> 8) * (probability >> 6)) >> 1) + 4;
        var vw = v << (WindowSize - 16);
        var bit = 1;
        var newRange = v;
        if (dif >= vw)
        {
            newRange = r - v;
            dif -= vw;
            bit = 0;
        }

        Normalize(dif, newRange);
        return bit;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Normalize(uint dif, uint range)
    {
        var d = 16 - (32 - BitOperations.LeadingZeroCount(range));
        _count -= d;
        _dif = ((dif + 1) << d) - 1;
        _range = range << d;
        if (_count < 0)
            Refill();
    }

    private void Refill()
    {
        var dif = _dif;
        var count = _count;
        var position = _position;
        var shift = WindowSize - 9 - (count + 15);
        for (; shift >= 0 && position < _end; shift -= 8, position++)
        {
            dif ^= (uint)_buffer[position] << shift;
            count += 8;
        }

        if (position >= _end)
        {
            _tellOffset += LotsOfBits - count;
            count = LotsOfBits;
        }

        _dif = dif;
        _count = count;
        _position = position;
    }

    /// <summary>libaom's <c>update_cdf</c>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Adapt(Span<ushort> cdf, int symbol, int symbols)
    {
        var count = cdf[symbols];
        var rate = 4 + (count >> 4) + (symbols > 3 ? 1 : 0);
        for (var i = 0; i < symbols - 1; i++)
        {
            if (i < symbol)
                cdf[i] += (ushort)((32768 - cdf[i]) >> rate);
            else
                cdf[i] -= (ushort)(cdf[i] >> rate);
        }

        if (count < 32)
            cdf[symbols]++;
    }
}
