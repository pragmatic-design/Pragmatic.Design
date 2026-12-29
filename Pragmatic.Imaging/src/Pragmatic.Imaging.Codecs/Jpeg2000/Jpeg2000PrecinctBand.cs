namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     What one precinct holds of one subband (T.800 B.6, B.7): its code-blocks in raster order and the two tag trees a
///     packet header codes them by, inclusion and zero bit-planes.
/// </summary>
internal sealed class Jpeg2000PrecinctBand(int blocksAcross, int blocksDown, Jpeg2000CodeBlock[] codeBlocks)
{
    public int BlocksAcross => blocksAcross;
    public int BlocksDown => blocksDown;
    public Jpeg2000CodeBlock[] CodeBlocks => codeBlocks;
    public Jpeg2000TagTree Inclusion { get; } = new(Math.Max(1, blocksAcross), Math.Max(1, blocksDown));
    public Jpeg2000TagTree ZeroBitPlanes { get; } = new(Math.Max(1, blocksAcross), Math.Max(1, blocksDown));
}
