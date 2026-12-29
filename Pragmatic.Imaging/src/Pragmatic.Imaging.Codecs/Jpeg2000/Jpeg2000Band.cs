namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     A subband of one resolution (T.800 B.5): its kind, its rectangle (Equation B-15), the exponent and mantissa of its
///     quantization, where its coefficients go in the tile-component's buffer, beside the lower resolution's, and all its
///     code-blocks, whichever precinct holds them.
/// </summary>
internal sealed class Jpeg2000Band(Jpeg2000BandKind kind, long x0, long y0, long x1, long y1, int exponent, int mantissa, int bufferX, int bufferY)
{
    public Jpeg2000BandKind Kind => kind;
    public long X0 => x0;
    public long Y0 => y0;
    public long X1 => x1;
    public long Y1 => y1;
    public int Width => (int)(x1 - x0);
    public int Height => (int)(y1 - y0);
    public int Exponent => exponent;
    public int Mantissa => mantissa;
    public int BufferX => bufferX;
    public int BufferY => bufferY;

    /// <summary>The code-blocks of every precinct, coordinates from the band's origin.</summary>
    public List<Jpeg2000CodeBlock> CodeBlocks { get; } = [];

    /// <summary>The log2 of the band's gain (Table E-1): 0 for LL, 1 for HL and LH, 2 for HH.</summary>
    public int GainBits => Kind switch
    {
        Jpeg2000BandKind.LL => 0,
        Jpeg2000BandKind.HH => 2,
        _ => 1,
    };
}
