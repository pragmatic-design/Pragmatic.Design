namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     A resolution of a tile-component (T.800 B.5, B.6): its rectangle (Equation B-14), its subbands (LL alone at the lowest,
///     HL, LH and HH above it), and its precincts, each with what it holds of every subband; a resolution with no samples
///     has no precinct, and so no packet.
/// </summary>
internal sealed class Jpeg2000Resolution(long x0, long y0, long x1, long y1, Jpeg2000Band[] bands, int precinctWidthExponent,
    int precinctHeightExponent, int precinctsAcross, int precinctsDown, Jpeg2000PrecinctBand[][] precincts)
{
    public long X0 => x0;
    public long Y0 => y0;
    public long X1 => x1;
    public long Y1 => y1;
    public int Width => (int)(x1 - x0);
    public int Height => (int)(y1 - y0);
    public Jpeg2000Band[] Bands => bands;
    public int PrecinctWidthExponent => precinctWidthExponent;
    public int PrecinctHeightExponent => precinctHeightExponent;
    public int PrecinctsAcross => precinctsAcross;
    public int PrecinctsDown => precinctsDown;

    /// <summary>Each precinct, in raster order, as what it holds of each subband, in the order of <see cref="Bands" />.</summary>
    public Jpeg2000PrecinctBand[][] Precincts => precincts;
}
