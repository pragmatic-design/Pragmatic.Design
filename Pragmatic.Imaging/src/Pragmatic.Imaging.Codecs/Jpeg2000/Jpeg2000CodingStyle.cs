namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     The coding style of one component, from COD or COC (T.800 A.6.1, A.6.2): its decomposition levels, its code-block
///     size as exponents of two, the code-block style bits of Table A.19, the wavelet, and the precinct size of each
///     resolution as exponents of two (15 for each when the marker defines none).
/// </summary>
internal sealed record Jpeg2000CodingStyle(int Levels, int CodeBlockWidthExponent, int CodeBlockHeightExponent, int CodeBlockStyle,
    bool IsReversible, byte[] PrecinctExponents)
{
    /// <summary>Selective arithmetic coding bypass.</summary>
    public const int Bypass = 0x01;

    /// <summary>Reset of the context probabilities at the end of each pass.</summary>
    public const int Reset = 0x02;

    /// <summary>Termination of the arithmetic coder at the end of each pass.</summary>
    public const int TerminateEachPass = 0x04;

    /// <summary>Vertically causal contexts.</summary>
    public const int VerticallyCausal = 0x08;

    /// <summary>Segmentation symbols at the end of each cleanup pass.</summary>
    public const int SegmentationSymbols = 0x20;

    /// <summary>The precinct width exponent of resolution <paramref name="resolution" />, low four bits of its byte.</summary>
    public int PrecinctWidthExponent(int resolution) => PrecinctExponents[resolution] & 0x0F;

    /// <summary>The precinct height exponent of resolution <paramref name="resolution" />, high four bits of its byte.</summary>
    public int PrecinctHeightExponent(int resolution) => PrecinctExponents[resolution] >> 4;
}
