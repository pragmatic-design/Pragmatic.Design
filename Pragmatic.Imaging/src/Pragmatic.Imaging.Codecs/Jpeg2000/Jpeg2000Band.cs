namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     A subband of one resolution (T.800 B.5): its kind, its size (Equation B-15), its
///     code-blocks in raster order with the two tag trees of its one precinct, the exponent and mantissa of its
///     quantization, and where its coefficients go in the tile-component's buffer, beside the lower resolution's.
/// </summary>
internal sealed class Jpeg2000Band
{
    public Jpeg2000Band(Jpeg2000BandKind kind, long x0, long y0, long x1, long y1, int widthExponent, int heightExponent, int exponent,
        int mantissa, int bufferX, int bufferY)
    {
        Kind = kind;
        Width = (int)(x1 - x0);
        Height = (int)(y1 - y0);
        Exponent = exponent;
        Mantissa = mantissa;
        BufferX = bufferX;
        BufferY = bufferY;
        if (Width == 0 || Height == 0)
        {
            CodeBlocks = [];
            return;
        }

        // Code-blocks partition the subband on a grid anchored at its origin (B.7).
        var first = (X: x0 >> widthExponent, Y: y0 >> heightExponent);
        BlocksAcross = (int)(((x1 - 1) >> widthExponent) - first.X + 1);
        BlocksDown = (int)(((y1 - 1) >> heightExponent) - first.Y + 1);
        CodeBlocks = new Jpeg2000CodeBlock[BlocksAcross * BlocksDown];
        for (var j = 0; j < BlocksDown; j++)
        {
            for (var i = 0; i < BlocksAcross; i++)
            {
                var bx0 = Math.Max(x0, (first.X + i) << widthExponent);
                var by0 = Math.Max(y0, (first.Y + j) << heightExponent);
                var bx1 = Math.Min(x1, (first.X + i + 1) << widthExponent);
                var by1 = Math.Min(y1, (first.Y + j + 1) << heightExponent);
                CodeBlocks[j * BlocksAcross + i] = new Jpeg2000CodeBlock((int)(bx0 - x0), (int)(by0 - y0), (int)(bx1 - x0), (int)(by1 - y0));
            }
        }

        Inclusion = new Jpeg2000TagTree(BlocksAcross, BlocksDown);
        ZeroBitPlanes = new Jpeg2000TagTree(BlocksAcross, BlocksDown);
    }

    public Jpeg2000BandKind Kind { get; }
    public int Width { get; }
    public int Height { get; }
    public int BlocksAcross { get; }
    public int BlocksDown { get; }
    public Jpeg2000CodeBlock[] CodeBlocks { get; }
    public Jpeg2000TagTree? Inclusion { get; }
    public Jpeg2000TagTree? ZeroBitPlanes { get; }
    public int Exponent { get; }
    public int Mantissa { get; }
    public int BufferX { get; }
    public int BufferY { get; }

    /// <summary>The log2 of the band's gain (Table E-1): 0 for LL, 1 for HL and LH, 2 for HH.</summary>
    public int GainBits => Kind switch
    {
        Jpeg2000BandKind.LL => 0,
        Jpeg2000BandKind.HH => 2,
        _ => 1,
    };
}
