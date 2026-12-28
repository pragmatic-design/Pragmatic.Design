using Pragmatic.Imaging.Codecs.Arithmetic;

namespace Pragmatic.Imaging.Codecs.Jbig2;

/// <summary>
///     The values a text region reads (T.88 6.4.6 to 6.4.11), from the arithmetic integer decoders or from Huffman
///     tables: the text region decoding procedure is the same for both, and the symbol dictionary's aggregate symbols
///     run it with the dictionary's own coding.
/// </summary>
internal interface IJbig2TextValues
{
    /// <summary>STRIPT at the start and DT at each strip (IADT, SBHUFFDT).</summary>
    int DeltaT();

    /// <summary>DFS, the first symbol's S of a strip against the previous strip's (IAFS, SBHUFFFS).</summary>
    int FirstS();

    /// <summary>IDS, the next symbol's S against the end of the previous one, or false at the end of the strip (IADS, SBHUFFDS).</summary>
    bool TryDeltaS(out int value);

    /// <summary>CURT, the symbol's T within its strip (IAIT, or LOGSBSTRIPS bits).</summary>
    int CurrentT(int logStrips);

    /// <summary>The symbol's identifier in the list of symbols the region draws from (IAID, SBSYMCODES).</summary>
    int SymbolId();

    /// <summary>RI, whether the symbol is refined (IARI, or one bit).</summary>
    bool Refined();

    /// <summary>
    ///     RDW, RDH, RDX and RDY of a refined symbol, and the coder its bitmap is decoded from: the region's own, or with
    ///     Huffman coding one started on the bytes the size that follows them gives.
    /// </summary>
    (int Dw, int Dh, int Dx, int Dy, MqDecoder Coder) Refinement();

    /// <summary>Moves past a refined symbol's bitmap, where its bytes were counted.</summary>
    void EndRefinement();
}
