namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     The bits of a packet header (T.800 B.10.1), most significant first; a byte that follows 0xFF holds seven, its top
///     bit stuffed. Past the end of the data it reads zeros, so a truncated header ends in empty contributions.
/// </summary>
internal sealed class Jpeg2000PacketBitReader(ReadOnlyMemory<byte> data, int position)
{
    private int _byte;
    private int _bits;

    /// <summary>Where the next unread byte is.</summary>
    public int Position => position;

    public int ReadBit()
    {
        if (_bits == 0)
        {
            _bits = _byte == 0xFF ? 7 : 8;
            _byte = position < data.Length ? data.Span[position] : 0;
            position++;
        }

        _bits--;
        return (_byte >> _bits) & 1;
    }

    public int ReadBits(int count)
    {
        var value = 0;
        for (var i = 0; i < count; i++)
            value = (value << 1) | ReadBit();
        return value;
    }

    /// <summary>
    ///     Ends the header on a byte boundary: when its last byte is 0xFF, the stuffed byte after it belongs to the
    ///     header too (B.10.1).
    /// </summary>
    public void Align()
    {
        if (_byte == 0xFF)
        {
            _byte = 0;
            position++;
        }

        _bits = 0;
    }
}
