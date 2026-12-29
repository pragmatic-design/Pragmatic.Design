namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     A resolution of a tile-component (T.800 B.5): its rectangle (Equation B-14), its subbands (LL alone at the
///     lowest, HL, LH and HH above it), and whether it has a precinct and so packets: an empty resolution has none.
/// </summary>
internal sealed class Jpeg2000Resolution(long x0, long y0, long x1, long y1, Jpeg2000Band[] bands)
{
    public long X0 => x0;
    public long Y0 => y0;
    public int Width => (int)(x1 - x0);
    public int Height => (int)(y1 - y0);
    public Jpeg2000Band[] Bands => bands;
    public bool HasPacket => x1 > x0 && y1 > y0;
}
