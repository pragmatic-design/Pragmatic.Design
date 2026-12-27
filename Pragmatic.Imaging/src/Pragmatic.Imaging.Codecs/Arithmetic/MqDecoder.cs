namespace Pragmatic.Imaging.Codecs.Arithmetic;

/// <summary>
///     The MQ arithmetic decoder of JBIG2 (ITU-T T.88, Annex E) and JPEG 2000 (ITU-T T.800, Annex C), in the software
///     convention both specify: INITDEC, DECODE and BYTEIN over a 32-bit C register. A context is a byte its owner keeps,
///     the state index shifted left once with the more probable symbol in the low bit; it starts at the state its coding
///     names (0 in JBIG2; 0, 3, 4 or 46 in JPEG 2000) and is updated in place.
/// </summary>
/// <remarks>
///     Past the end of the data the decoder is fed 0xFF00, as it is after a marker, so a truncated or hostile segment
///     decodes to some symbols and never reads outside its data: the caller bounds the work by what it asks for.
/// </remarks>
internal sealed class MqDecoder
{
    private readonly ReadOnlyMemory<byte> _data;
    private int _position;
    private uint _c;
    private uint _a;
    private int _ct;

    public MqDecoder(ReadOnlyMemory<byte> data)
    {
        _data = data;
        // INITDEC (T.88 Figure E.20, T.800 Figure C.20).
        _c = (uint)ByteAt(0) << 16;
        ByteIn();
        _c <<= 7;
        _ct -= 7;
        _a = 0x8000;
    }

    /// <summary>DECODE (T.88 Figure E.15): the next symbol, 0 or 1, in <paramref name="context" />, which it updates.</summary>
    public int Decode(ref byte context)
    {
        var state = context >> 1;
        var mps = context & 1;
        uint qe = MqStates.Qe[state];
        int symbol;
        _a -= qe;
        if ((_c >> 16) < qe)
        {
            // LPS_EXCHANGE (Figure E.17): the interval below Qe is the less probable symbol's unless it is the larger one.
            if (_a < qe)
            {
                symbol = mps;
                state = MqStates.NextMps[state];
            }
            else
            {
                symbol = 1 - mps;
                if (MqStates.Switch[state])
                    mps = symbol;
                state = MqStates.NextLps[state];
            }

            _a = qe;
        }
        else
        {
            _c -= qe << 16;
            if ((_a & 0x8000) != 0)
                return mps;

            // MPS_EXCHANGE (Figure E.16).
            if (_a < qe)
            {
                symbol = 1 - mps;
                if (MqStates.Switch[state])
                    mps = symbol;
                state = MqStates.NextLps[state];
            }
            else
            {
                symbol = mps;
                state = MqStates.NextMps[state];
            }
        }

        // RENORMD (Figure E.18).
        do
        {
            if (_ct == 0)
                ByteIn();
            _a <<= 1;
            _c <<= 1;
            _ct--;
        }
        while ((_a & 0x8000) == 0);

        context = (byte)((state << 1) | mps);
        return symbol;
    }

    // BYTEIN (Figure E.19): after 0xFF a byte above 0x8F is a marker, which is not read; 1s are fed in its place.
    private void ByteIn()
    {
        if (ByteAt(_position) == 0xFF)
        {
            if (ByteAt(_position + 1) > 0x8F)
            {
                _c += 0xFF00;
                _ct = 8;
            }
            else
            {
                _position++;
                _c += (uint)ByteAt(_position) << 9;
                _ct = 7;
            }
        }
        else
        {
            _position++;
            _c += (uint)ByteAt(_position) << 8;
            _ct = 8;
        }
    }

    // A byte past the end reads as 0xFF, so the end behaves as a marker does.
    private int ByteAt(int index) => index < _data.Length ? _data.Span[index] : 0xFF;
}
