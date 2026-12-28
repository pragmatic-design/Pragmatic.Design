using Pragmatic.Imaging.Codecs.Tests.Arithmetic;

namespace Pragmatic.Imaging.Codecs.Tests.Jbig2;

/// <summary>
///     The encoding side of an IAx decoder (T.88 A.2, Table A.1), with its own 512 contexts, for tests. A null value is
///     the out-of-band value.
/// </summary>
internal sealed class Jbig2IntegerEncoder
{
    private readonly byte[] _contexts = new byte[512];
    private int _prev;

    public void Encode(MqEncoder coder, int? value)
    {
        _prev = 1;
        if (value is null)
        {
            // OOB is a negative zero: the sign, the shortest range, and zero in it.
            Bit(coder, 1);
            Bit(coder, 0);
            Bits(coder, 0, 2);
            return;
        }

        var v = value.Value;
        Bit(coder, v < 0 ? 1 : 0);
        long magnitude = Math.Abs((long)v);
        (int Prefix, int Length, int Offset)[] ranges = [(0, 2, 0), (1, 4, 4), (2, 6, 20), (3, 8, 84), (4, 12, 340), (5, 32, 4436)];
        var range = ranges.Last(r => magnitude >= r.Offset);
        for (var i = 0; i < range.Prefix; i++)
            Bit(coder, 1);
        if (range.Prefix < 5)
            Bit(coder, 0);
        Bits(coder, magnitude - range.Offset, range.Length);
    }

    private void Bits(MqEncoder coder, long value, int count)
    {
        for (var i = count - 1; i >= 0; i--)
            Bit(coder, (int)((value >> i) & 1));
    }

    private void Bit(MqEncoder coder, int bit)
    {
        coder.Encode(ref _contexts[_prev], bit);
        _prev = _prev < 256 ? (_prev << 1) | bit : (((_prev << 1) | bit) & 511) | 256;
    }
}
