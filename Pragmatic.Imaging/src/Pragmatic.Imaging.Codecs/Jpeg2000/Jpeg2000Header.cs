namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     What the codestream says before the packets of its one tile: the SIZ marker, the progression order, the number of
///     quality layers, whether a colour transform applies, whether SOP and EPH markers frame the packets, the coding style
///     and quantization of each component, and the packet data of the tile, its tile-parts joined.
/// </summary>
internal sealed record Jpeg2000Header(Jpeg2000Siz Siz, int Progression, int Layers, bool MultipleComponentTransform, bool UsesSop,
    bool UsesEph, Jpeg2000CodingStyle[] Styles, Jpeg2000Quantization[] Quantizations, ReadOnlyMemory<byte> TileData);
