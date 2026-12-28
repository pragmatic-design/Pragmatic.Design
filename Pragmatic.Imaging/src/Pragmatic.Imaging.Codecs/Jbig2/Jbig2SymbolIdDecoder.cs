using Pragmatic.Imaging.Codecs.Arithmetic;

namespace Pragmatic.Imaging.Codecs.Jbig2;

/// <summary>
///     The arithmetic decoding procedure for symbol identifiers of T.88 A.3 (IAID): a number of <c>SBSYMCODELEN</c> bits,
///     each decoded in the context of the bits before it.
/// </summary>
internal sealed class Jbig2SymbolIdDecoder
{
    private readonly byte[] _contexts;
    private readonly int _length;

    public Jbig2SymbolIdDecoder(int codeLength)
    {
        // SBSYMCODELEN is the bits that number the symbols, at most 32 of them for 2^32 symbols; a budget bounds the
        // symbols long before that, and the contexts are 2^(SBSYMCODELEN + 1).
        if (codeLength is < 0 or > 24)
            throw new ImageDecodeException($"JBIG2: a symbol code length of {codeLength} bits is out of range.");
        _length = codeLength;
        _contexts = new byte[1 << (codeLength + 1)];
    }

    public int Decode(MqDecoder coder)
    {
        var prev = 1;
        for (var i = 0; i < _length; i++)
            prev = (prev << 1) | coder.Decode(ref _contexts[prev]);
        return prev - (1 << _length);
    }
}
