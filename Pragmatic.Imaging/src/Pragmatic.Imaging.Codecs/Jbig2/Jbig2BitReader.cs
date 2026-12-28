namespace Pragmatic.Imaging.Codecs.Jbig2;

/// <summary>
///     The bits of a segment's data, most significant first, as the Huffman-coded procedures read them. Past the end it
///     reads zeros, and says so in <see cref="Overrun" />: a decoder that needs the bits checks it, one that bounds its work
///     another way need not.
/// </summary>
internal sealed class Jbig2BitReader(ReadOnlyMemory<byte> data)
{
    private int _byte;
    private int _bit;

    /// <summary>The next byte to read once aligned: where an MMR-coded bitmap that follows starts.</summary>
    public int BytePosition => _bit == 0 ? _byte : _byte + 1;

    /// <summary>Whether a bit past the end of the data was asked for.</summary>
    public bool Overrun { get; private set; }

    public int ReadBit()
    {
        if (_byte >= data.Length)
        {
            _byte = data.Length;
            Overrun = true;
            return 0;
        }

        var bit = (data.Span[_byte] >> (7 - _bit)) & 1;
        if (++_bit == 8)
        {
            _bit = 0;
            _byte++;
        }

        return bit;
    }

    /// <summary>The next <paramref name="count" /> bits, at most 32, as an unsigned number.</summary>
    public uint ReadBits(int count)
    {
        uint value = 0;
        for (var i = 0; i < count; i++)
            value = (value << 1) | (uint)ReadBit();
        return value;
    }

    /// <summary>Skips to the next byte boundary, as T.88 does after a symbol's height class or a text region's table.</summary>
    public void Align()
    {
        if (_bit == 0)
            return;
        _bit = 0;
        _byte++;
    }

    /// <summary>Skips <paramref name="count" /> whole bytes from an aligned position, such as a collective bitmap read elsewhere.</summary>
    public void SkipBytes(int count)
    {
        Align();
        _byte = (int)Math.Min((long)_byte + count, data.Length);
    }
}
