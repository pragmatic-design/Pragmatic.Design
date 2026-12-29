namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>The four kinds of subband (T.800 Annex F), in the order a resolution lists them: low or high pass across, then down.</summary>
internal enum Jpeg2000BandKind
{
    LL,
    HL,
    LH,
    HH,
}
