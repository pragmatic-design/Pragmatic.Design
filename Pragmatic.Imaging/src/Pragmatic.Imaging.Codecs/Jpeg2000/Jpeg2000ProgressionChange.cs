namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     One progression of a POC marker (T.800 A.6.6), or the whole tile in the COD's order when there is none: the packets
///     of the resolutions from <see cref="ResolutionStart" /> and components from <see cref="ComponentStart" />, to
///     <see cref="ResolutionEnd" />, <see cref="ComponentEnd" /> and <see cref="LayerEnd" /> exclusive, in
///     <see cref="Order" />, less those an earlier progression already gave.
/// </summary>
internal sealed record Jpeg2000ProgressionChange(int ResolutionStart, int ComponentStart, int LayerEnd, int ResolutionEnd, int ComponentEnd,
    int Order)
{
    public const int Lrcp = 0, Rlcp = 1, Rpcl = 2, Pcrl = 3, Cprl = 4;
}
