namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     How a frame is cut into tiles, with uniform spacing (AV1 5.9.15, <c>tile_info()</c>). A frame under
///     <see cref="LeastTiledSamples" /> is one tile, coded on one thread. A larger one aims at a tile per 256×256 samples,
///     as ravif does at its default speed, and at no more than four, cutting the longer side of the tile each time as
///     rav1e does; never fewer tiles than the specification requires — none wider than 4,096 samples, none larger than
///     4,096 × 2,304.
/// </summary>
/// <remarks>
///     The count follows the image, not the machine: the same image is the same file wherever it is encoded. ravif aims at
///     no more tiles than threads, which makes its output depend on the host.
/// </remarks>
internal readonly record struct Av1TileLayout
{
    /// <summary>The fewest samples a frame has before it is cut: about a megapixel.</summary>
    public const int LeastTiledSamples = 1 << 20;

    // The samples a tile aims at: ravif's min_tile_size at speed 4, squared.
    private const int TargetTileSamples = 256 * 256;

    // The most tiles a frame aims at. Each tile starts its symbol statistics afresh, so a frame cut finer is a larger
    // file: on a 2 MP image, 49 tiles cost a fifth more than 4, and 4 cost what ravif's 4 do. ravif cuts as many tiles
    // as the host has threads, so on a four-thread host it writes the smaller file; four tiles hold its size there and
    // its time on a 32-thread one.
    private const int MostTiles = 4;

    private const int MaxTileWidthSuperblocks = 4096 / 64;
    private const int MaxTileAreaSuperblocks = 4096 * 2304 / (64 * 64);
    private const int MaxTileColumns = 64;
    private const int MaxTileRows = 64;

    private Av1TileLayout(int superblockCols, int superblockRows, int target)
    {
        MinColsLog2 = TileLog2(MaxTileWidthSuperblocks, superblockCols);
        MaxColsLog2 = TileLog2(1, Math.Min(superblockCols, MaxTileColumns));
        MaxRowsLog2 = TileLog2(1, Math.Min(superblockRows, MaxTileRows));
        var minTilesLog2 = Math.Max(MinColsLog2, TileLog2(MaxTileAreaSuperblocks, superblockRows * superblockCols));

        // rav1e's search: from the fewest tiles allowed, cut the longer side of the tile until there are enough.
        var colsLog2 = MinColsLog2;
        var rowsLog2 = Math.Max(minTilesLog2 - colsLog2, 0);
        while (true)
        {
            var width = Span(superblockCols, colsLog2);
            var height = Span(superblockRows, rowsLog2);
            if (Tiles(superblockCols, width) * Tiles(superblockRows, height) >= target)
                break;
            if (height >= width && rowsLog2 < MaxRowsLog2)
                rowsLog2++;
            else if (colsLog2 < MaxColsLog2)
                colsLog2++;
            else if (rowsLog2 < MaxRowsLog2)
                rowsLog2++;
            else
                break;
        }

        ColsLog2 = colsLog2;
        MinRowsLog2 = Math.Max(minTilesLog2 - colsLog2, 0);
        RowsLog2 = Math.Max(rowsLog2, MinRowsLog2);
        TileWidth = Span(superblockCols, ColsLog2);
        TileHeight = Span(superblockRows, RowsLog2);
        Cols = Tiles(superblockCols, TileWidth);
        Rows = Tiles(superblockRows, TileHeight);
    }

    public int MinColsLog2 { get; }

    public int MaxColsLog2 { get; }

    public int MinRowsLog2 { get; }

    public int MaxRowsLog2 { get; }

    /// <summary>TileColsLog2: what <c>increment_tile_cols_log2</c> counts up to from <see cref="MinColsLog2" />.</summary>
    public int ColsLog2 { get; }

    /// <summary>TileRowsLog2: what <c>increment_tile_rows_log2</c> counts up to from <see cref="MinRowsLog2" />.</summary>
    public int RowsLog2 { get; }

    /// <summary>The width of every tile but perhaps the last in its row, in superblocks.</summary>
    public int TileWidth { get; }

    /// <summary>The height of every tile but perhaps the last in its column, in superblocks.</summary>
    public int TileHeight { get; }

    /// <summary>TileCols: fewer than 1 &lt;&lt; <see cref="ColsLog2" /> when the last columns would be empty.</summary>
    public int Cols { get; }

    public int Rows { get; }

    public int Count => Cols * Rows;

    /// <summary>The layout of a frame <paramref name="width" /> by <paramref name="height" /> samples.</summary>
    public static Av1TileLayout For(int width, int height)
    {
        var samples = (long)width * height;
        var target = samples < LeastTiledSamples ? 1 : (int)Math.Min(samples / TargetTileSamples, MostTiles);
        return new Av1TileLayout((width + 63) >> 6, (height + 63) >> 6, target);
    }

    // The superblocks a tile spans with 1 << log2 tiles across superblocks, as uniform spacing rounds it.
    private static int Span(int superblocks, int log2) => (superblocks + (1 << log2) - 1) >> log2;

    private static int Tiles(int superblocks, int span) => (superblocks + span - 1) / span;

    // tile_log2(): the least k with blockSize << k at least target.
    private static int TileLog2(int blockSize, int target)
    {
        var k = 0;
        while ((blockSize << k) < target)
            k++;
        return k;
    }
}
