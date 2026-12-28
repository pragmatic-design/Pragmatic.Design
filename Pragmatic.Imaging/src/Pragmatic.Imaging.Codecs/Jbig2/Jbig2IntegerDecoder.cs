using Pragmatic.Imaging.Codecs.Arithmetic;

namespace Pragmatic.Imaging.Codecs.Jbig2;

/// <summary>
///     The arithmetic integer decoding procedure of T.88 A.2: one of the IAx decoders (IADH, IADW, IAEX, IAFS, IADS, IADT,
///     IAIT, IARI, IARDW, IARDH, IARDX, IARDY), each with its own 512 contexts, all sharing one MQ decoder.
/// </summary>
internal sealed class Jbig2IntegerDecoder
{
    private readonly byte[] _contexts = new byte[512];
    private int _prev;

    /// <summary>
    ///     The next integer, or false for the out-of-band value (a negative zero), which ends a list such as a strip's
    ///     symbols or a height class's widths.
    /// </summary>
    public bool TryDecode(MqDecoder coder, out int value)
    {
        _prev = 1;
        var negative = Bit(coder) != 0;
        long magnitude;
        if (Bit(coder) == 0)
            magnitude = Bits(coder, 2);
        else if (Bit(coder) == 0)
            magnitude = Bits(coder, 4) + 4;
        else if (Bit(coder) == 0)
            magnitude = Bits(coder, 6) + 20;
        else if (Bit(coder) == 0)
            magnitude = Bits(coder, 8) + 84;
        else if (Bit(coder) == 0)
            magnitude = Bits(coder, 12) + 340;
        else
            magnitude = Bits(coder, 32) + 4436;

        if (negative && magnitude == 0)
        {
            value = 0;
            return false;
        }

        if (magnitude > int.MaxValue)
            throw new ImageDecodeException($"JBIG2: an arithmetic integer of {(negative ? "-" : "")}{magnitude} is out of range.");
        value = negative ? -(int)magnitude : (int)magnitude;
        return true;
    }

    /// <summary>The next integer, where the out-of-band value is not allowed.</summary>
    public int Decode(MqDecoder coder, string what) =>
        TryDecode(coder, out var value) ? value : throw new ImageDecodeException($"JBIG2: {what} is out of band.");

    private long Bits(MqDecoder coder, int count)
    {
        long value = 0;
        for (var i = 0; i < count; i++)
            value = (value << 1) | (uint)Bit(coder);
        return value;
    }

    // A.2: the context is the bits decoded so far, the last eight of them once there are more than eight.
    private int Bit(MqDecoder coder)
    {
        var bit = coder.Decode(ref _contexts[_prev]);
        _prev = _prev < 256 ? (_prev << 1) | bit : (((_prev << 1) | bit) & 511) | 256;
        return bit;
    }
}
