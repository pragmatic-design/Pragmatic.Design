namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     The SIZ marker (T.800 A.5.1): the reference grid, from (<see cref="X0" />, <see cref="Y0" />) to
///     (<see cref="X1" />, <see cref="Y1" />) exclusive, its tiling, and the components.
/// </summary>
internal sealed record Jpeg2000Siz(long X0, long Y0, long X1, long Y1, long TileWidth, long TileHeight, long TileX0, long TileY0,
    Jpeg2000ComponentInfo[] Components)
{
    /// <summary>The number of tiles across, Equation B-5.</summary>
    public long TilesAcross => CeilDiv(X1 - TileX0, TileWidth);

    /// <summary>The number of tiles down, Equation B-5.</summary>
    public long TilesDown => CeilDiv(Y1 - TileY0, TileHeight);

    public static long CeilDiv(long value, long divisor) => (value + divisor - 1) / divisor;
}
