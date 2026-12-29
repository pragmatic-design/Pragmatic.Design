using Pragmatic.Imaging.Codecs.Arithmetic;

namespace Pragmatic.Imaging.Codecs.Tests.Arithmetic;

/// <summary>
///     The MQ encoder of T.88 Annex E (software convention: ENCODE, RENORME, BYTEOUT and FLUSH, which ends the data with
///     0xFFAC), for tests that need data a decoder is to read back. Written from the figures of the annex, as the coder in
///     scripts/jbig2-references is; nothing in the library encodes.
/// </summary>
internal sealed class MqEncoder
{
    private readonly List<byte> _bytes = [0];
    private uint _a = 0x8000;
    private uint _c;
    private int _ct = 12;

    public void Encode(ref byte context, int symbol)
    {
        var state = context >> 1;
        var mps = context & 1;
        uint qe = MqStates.Qe[state];
        _a -= qe;
        if (symbol == mps)
        {
            if ((_a & 0x8000) != 0)
            {
                _c += qe;
                return;
            }

            if (_a < qe)
                _a = qe;
            else
                _c += qe;
            state = MqStates.NextMps[state];
        }
        else
        {
            if (_a < qe)
                _c += qe;
            else
                _a = qe;
            if (MqStates.Switch[state])
                mps = 1 - mps;
            state = MqStates.NextLps[state];
        }

        context = (byte)((state << 1) | mps);
        do
        {
            _a <<= 1;
            _c <<= 1;
            _ct--;
            if (_ct == 0)
                ByteOut();
        }
        while ((_a & 0x8000) == 0);
    }

    /// <summary>FLUSH, and the data: what follows the byte before the start.</summary>
    public byte[] Finish()
    {
        var temp = _c + _a;
        _c |= 0xFFFF;
        if (_c >= temp)
            _c -= 0x8000;
        _c <<= _ct;
        ByteOut();
        _c <<= _ct;
        ByteOut();
        if (_bytes[^1] != 0xFF)
            _bytes.Add(0xFF);
        _bytes.Add(0xAC);
        if (_bytes[0] != 0)
            throw new InvalidOperationException("The MQ encoder carried into the byte before its data.");
        return [.. _bytes.Skip(1)];
    }

    private void ByteOut()
    {
        if (_bytes[^1] == 0xFF)
        {
            Emit7();
            return;
        }

        if (_c < 0x8000000)
        {
            _bytes.Add((byte)((_c >> 19) & 0xFF));
            _c &= 0x7FFFF;
            _ct = 8;
            return;
        }

        _bytes[^1]++;
        if (_bytes[^1] == 0xFF)
        {
            _c &= 0x7FFFFFF;
            Emit7();
            return;
        }

        _bytes.Add((byte)((_c >> 19) & 0xFF));
        _c &= 0x7FFFF;
        _ct = 8;
    }

    private void Emit7()
    {
        _bytes.Add((byte)(_c >> 20));
        _c &= 0xFFFFF;
        _ct = 7;
    }
}
