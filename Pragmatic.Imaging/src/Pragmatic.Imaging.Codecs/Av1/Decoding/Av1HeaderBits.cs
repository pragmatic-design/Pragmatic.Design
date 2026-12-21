// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     The bit reader of AV1's headers (section 4.10 of the specification, libaom's <c>aom_read_bit_buffer</c>): bits
///     most significant first. A read past the end refuses the stream, where libaom calls its error handler.
/// </summary>
internal ref struct Av1HeaderBits(ReadOnlySpan<byte> data)
{
    private readonly ReadOnlySpan<byte> _data = data;
    private int _position;

    /// <summary>The bits read so far.</summary>
    public readonly int BitPosition => _position;

    /// <summary>The bytes the bits read so far reach into, the last one counted when partly read.</summary>
    public readonly int BytesRead => (_position + 7) >> 3;

    public int Bit()
    {
        var at = _position >> 3;
        if (at >= _data.Length)
            throw new ImageDecodeException("The AV1 header ends before its last field.");
        var bit = (_data[at] >> (7 - (_position & 7))) & 1;
        _position++;
        return bit;
    }

    public bool Flag() => Bit() != 0;

    /// <summary><c>f(n)</c> for <paramref name="bits" /> up to 31.</summary>
    public int Literal(int bits)
    {
        var value = 0;
        for (var bit = bits - 1; bit >= 0; bit--)
            value |= Bit() << bit;
        return value;
    }

    /// <summary><c>f(32)</c>, the one field wide enough to need all 32 bits.</summary>
    public uint UnsignedLiteral(int bits)
    {
        uint value = 0;
        for (var bit = bits - 1; bit >= 0; bit--)
            value |= (uint)Bit() << bit;
        return value;
    }

    /// <summary><c>su(1 + bits)</c>: <paramref name="bits" /> bits and a sign, two's complement.</summary>
    public int InverseSignedLiteral(int bits)
    {
        var shift = 32 - bits - 1;
        return (int)((uint)Literal(bits + 1) << shift) >> shift;
    }

    /// <summary><c>uvlc()</c>: <see cref="uint.MaxValue" /> for 32 leading zeros, as libaom answers.</summary>
    public uint Uvlc()
    {
        var leadingZeros = 0;
        while (leadingZeros < 32 && Bit() == 0)
            leadingZeros++;
        if (leadingZeros == 32)
            return uint.MaxValue;
        return ((1u << leadingZeros) - 1) + (uint)Literal(leadingZeros);
    }

    /// <summary><c>delta_q</c>: a flag, then <c>su(1 + 6)</c> when it is set.</summary>
    public int DeltaQ() => Flag() ? InverseSignedLiteral(6) : 0;

    /// <summary><c>ns(n)</c>, the non-symmetric unsigned code of section 4.10.7.</summary>
    public int NonSymmetric(int n)
    {
        if (n <= 1)
            return 0;
        var w = 32 - System.Numerics.BitOperations.LeadingZeroCount((uint)n);
        var m = (1 << w) - n;
        var v = Literal(w - 1);
        return v < m ? v : (v << 1) - m + Bit();
    }

    /// <summary><c>byte_alignment()</c>: skips to the next byte.</summary>
    public void ByteAlign() => _position = (_position + 7) & ~7;
}
