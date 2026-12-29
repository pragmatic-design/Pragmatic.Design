namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     The COD marker (T.800 A.6.1): its style bits (precincts defined, SOP and EPH markers), the progression order, the
///     number of quality layers, the multiple component transform, and the coding style it gives every component.
/// </summary>
internal sealed record Jpeg2000Cod(int Scod, int Progression, int Layers, int Mct, Jpeg2000CodingStyle Style)
{
    public bool UsesSop => (Scod & 2) != 0;

    public bool UsesEph => (Scod & 4) != 0;
}
