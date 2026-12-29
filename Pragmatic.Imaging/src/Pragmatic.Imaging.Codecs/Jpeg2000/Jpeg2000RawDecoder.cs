namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     The raw bits of a bypassed segment (T.800 D.6), most significant first; after 0xFF a byte holds seven, unless it
///     is above 0x8F, a marker the segment ends at. Past the end it reads ones, as the arithmetic decoder is fed 0xFF there.
/// </summary>
internal sealed class Jpeg2000RawDecoder(ReadOnlyMemory<byte> data)
{
    private int _position;
    private int _c;
    private int _ct;

    public int ReadBit()
    {
        if (_ct == 0)
        {
            if (_c == 0xFF)
            {
                var next = ByteAt(_position);
                if (next > 0x8F)
                {
                    _ct = 8;
                }
                else
                {
                    _c = next;
                    _position++;
                    _ct = 7;
                }
            }
            else
            {
                _c = ByteAt(_position);
                _position++;
                _ct = 8;
            }
        }

        _ct--;
        return (_c >> _ct) & 1;
    }

    private int ByteAt(int index) => index < data.Length ? data.Span[index] : 0xFF;
}
