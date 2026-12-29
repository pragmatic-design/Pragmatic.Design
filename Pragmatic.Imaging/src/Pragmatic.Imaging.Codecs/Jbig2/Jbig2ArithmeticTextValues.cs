using Pragmatic.Imaging.Codecs.Arithmetic;

namespace Pragmatic.Imaging.Codecs.Jbig2;

/// <summary>
///     A text region's values from the arithmetic integer decoders (T.88 6.4.6 to 6.4.11), each with its own contexts and
///     all reading one MQ decoder, which a refined symbol's bitmap reads too.
/// </summary>
/// <remarks>
///     A symbol dictionary passes its own IAID, IARDX and IARDY: its aggregate symbols and its singly refined ones read
///     them in turn, in the contexts one keeps for the other (6.5.8.2).
/// </remarks>
internal sealed class Jbig2ArithmeticTextValues(MqDecoder coder, Jbig2SymbolIdDecoder id, Jbig2IntegerDecoder? rdx = null,
    Jbig2IntegerDecoder? rdy = null) : IJbig2TextValues
{
    private readonly Jbig2IntegerDecoder _dt = new();
    private readonly Jbig2IntegerDecoder _fs = new();
    private readonly Jbig2IntegerDecoder _ds = new();
    private readonly Jbig2IntegerDecoder _it = new();
    private readonly Jbig2IntegerDecoder _ri = new();
    private readonly Jbig2IntegerDecoder _rdw = new();
    private readonly Jbig2IntegerDecoder _rdh = new();
    private readonly Jbig2IntegerDecoder _rdx = rdx ?? new();
    private readonly Jbig2IntegerDecoder _rdy = rdy ?? new();

    public int DeltaT() => _dt.Decode(coder, "a strip's T");

    public int FirstS() => _fs.Decode(coder, "a strip's first S");

    public bool TryDeltaS(out int value) => _ds.TryDecode(coder, out value);

    public int CurrentT(int logStrips) => _it.Decode(coder, "a symbol's T in its strip");

    public int SymbolId() => id.Decode(coder);

    public bool Refined() => _ri.Decode(coder, "a refinement indicator") != 0;

    public (int Dw, int Dh, int Dx, int Dy, MqDecoder Coder) Refinement() =>
        (_rdw.Decode(coder, "a refinement's width"), _rdh.Decode(coder, "a refinement's height"),
            _rdx.Decode(coder, "a refinement's x offset"), _rdy.Decode(coder, "a refinement's y offset"), coder);

    // The bitmap was read from the region's own coder: there are no counted bytes to move past.
    public void EndRefinement()
    {
    }
}
