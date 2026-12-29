namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     A codestream's headers: the SIZ marker, and each tile as its tile-parts describe it, null for a tile the codestream
///     holds no tile-part of.
/// </summary>
internal sealed record Jpeg2000Header(Jpeg2000Siz Siz, Jpeg2000TileHeader?[] Tiles);
