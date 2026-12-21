namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>The plain bits of AV1's headers, most significant first (the specification's <c>f(n)</c>), into a growing buffer.</summary>
internal sealed class Av1BitWriter
{
    private byte[] _bytes = new byte[64];
    private int _bits;

    /// <summary>The bytes written, the last one padded with zeros.</summary>
    public ReadOnlySpan<byte> Written => _bytes.AsSpan(0, (_bits + 7) >> 3);

    public void Bit(bool bit) => Bits(1, bit ? 1u : 0u);

    /// <summary>The low <paramref name="count" /> bits of <paramref name="value" />.</summary>
    public void Bits(int count, uint value)
    {
        for (var i = count - 1; i >= 0; i--)
        {
            if ((_bits >> 3) == _bytes.Length)
                Array.Resize(ref _bytes, _bytes.Length * 2);
            if (((value >> i) & 1) != 0)
                _bytes[_bits >> 3] |= (byte)(0x80 >> (_bits & 7));
            _bits++;
        }
    }

    /// <summary>The specification's <c>trailing_bits()</c>: a one, then zeros to the byte.</summary>
    public void TrailingBits()
    {
        Bit(true);
        ByteAlign();
    }

    /// <summary>Zeros to the next byte boundary.</summary>
    public void ByteAlign() => _bits = (_bits + 7) & ~7;

    public void Bytes(ReadOnlySpan<byte> bytes)
    {
        ByteAlign();
        foreach (var b in bytes)
            Bits(8, b);
    }
}
