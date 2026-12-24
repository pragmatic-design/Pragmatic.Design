namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     Codes a key frame as the tiles of its <see cref="Av1TileLayout" />, each by its own <see cref="Av1TileEncoder" />:
///     the first on the calling thread, the others on the thread pool at the same time, since a tile reads nothing outside
///     itself. A frame of one tile never leaves the calling thread.
/// </summary>
/// <remarks>
///     One instance lives in the thread's <see cref="Av1EncoderWorkspace" />, with the tile encoders it has needed so far:
///     an encode queues the tile encoders themselves as work items and waits on an event it keeps, so coding in parallel
///     allocates nothing.
/// </remarks>
internal sealed class Av1FrameEncoder
{
    private readonly Av1Frame _frame = new();
    private readonly List<Av1TileEncoder> _tiles = [];
    private readonly CountdownEvent _done = new(0);
    private readonly Av1Planes _deblocked = new();
    private readonly Av1DeblockJob _deblock = new();

    /// <summary>The layout of the frame <see cref="Encode" /> coded.</summary>
    public Av1TileLayout Layout { get; private set; }

    /// <summary>The λ of the frame <see cref="Encode" /> coded: the squared error one bit is worth.</summary>
    public double Lambda => _frame.Lambda;

    /// <summary>The loop filter level of the frame <see cref="Encode" /> coded, for the frame header.</summary>
    public int FilterLevel { get; private set; }

    /// <summary>The CDEF of the frame <see cref="Encode" /> coded, for the frame header.</summary>
    public Av1CdefSearch Cdef { get; } = new();

    /// <summary>The loop restoration of the frame <see cref="Encode" /> coded, for the frame header.</summary>
    public Av1RestorationSearch Restoration { get; } = new();

    /// <summary>The bytes each tile's size takes before it in the tile group: enough for the longest.</summary>
    public int TileSizeBytes { get; private set; }

    /// <summary>The tile group after its header: every tile, each but the last after its size.</summary>
    public int TilesLength { get; private set; }

    /// <summary>The segments of the frame <see cref="Encode" /> coded, and its base quantizer, for the frame header.</summary>
    public Av1Segmentation Segmentation => _frame.Segmentation;

    /// <summary>
    ///     Codes <paramref name="source" /> at <paramref name="qIndex" />, writing into <paramref name="recon" /> what a
    ///     decoder shows, every loop filter run; the tiles are then given by <see cref="WriteTiles" />.
    /// </summary>
    /// <remarks>
    ///     The tiles are coded first, their symbols kept, since intra prediction reads the samples before any loop filter.
    ///     Then the loop filter runs over the whole frame, across the tiles as the decoder runs it, and CDEF is chosen on what
    ///     it left and applied, then loop restoration on what CDEF left; only then are the tiles written, with the CDEF index
    ///     and the restoration units each superblock takes.
    /// </remarks>
    public void Encode(Av1Planes source, Av1Planes recon, int qIndex)
    {
        _frame.Rent(source, recon, qIndex, Av1TileEncoder.LambdaScale);
        FilterLevel = Av1Deblocker.LevelFor(_frame.BaseQIndex);
        Layout = Av1TileLayout.For(source.Width, source.Height);
        while (_tiles.Count < Layout.Count)
            _tiles.Add(new Av1TileEncoder());

        if (Layout.Count == 1)
        {
            _tiles[0].Encode(_frame, 0, 0, _frame.MiRows, _frame.MiCols);
        }
        else
        {
            _done.Reset(Layout.Count - 1);
            for (var tile = 1; tile < Layout.Count; tile++)
            {
                var (rowStart, colStart, rowEnd, colEnd) = Bounds(tile);
                _tiles[tile].Queue(_frame, rowStart, colStart, rowEnd, colEnd, _done);
                ThreadPool.UnsafeQueueUserWorkItem(_tiles[tile], preferLocal: false);
            }

            try
            {
                var (rowStart, colStart, rowEnd, colEnd) = Bounds(0);
                _tiles[0].Encode(_frame, rowStart, colStart, rowEnd, colEnd);
            }
            finally
            {
                // The queued tiles write into the frame's buffers: none may outlive this call, even when the first throws.
                _done.Wait();
            }

            for (var tile = 1; tile < Layout.Count; tile++)
                _tiles[tile].ThrowIfFailed();
        }

        _deblock.Filter(recon, _frame.Sizes, _frame.TxSizes, FilterLevel);
        _deblocked.Rent(source.Width, source.Height, source.Monochrome);
        _deblocked.CopyFrom(recon);
        Cdef.Run(_frame, _deblocked);
        Restoration.Run(_frame, _deblocked);
        for (var tile = 0; tile < Layout.Count; tile++)
            _tiles[tile].Write(Cdef, Restoration);

        var longest = 0;
        TilesLength = 0;
        for (var tile = 0; tile < Layout.Count; tile++)
        {
            TilesLength += _tiles[tile].Length;
            if (tile < Layout.Count - 1)
                longest = Math.Max(longest, _tiles[tile].Length);
        }

        TileSizeBytes = 1;
        while (TileSizeBytes < 4 && longest - 1 >= 1 << (8 * TileSizeBytes))
            TileSizeBytes++;
        TilesLength += (Layout.Count - 1) * TileSizeBytes;
    }

    /// <summary>The tile group after its header, <see cref="TilesLength" /> bytes, into <paramref name="destination" />.</summary>
    public void WriteTiles(Span<byte> destination)
    {
        var at = 0;
        for (var tile = 0; tile < Layout.Count; tile++)
        {
            var length = _tiles[tile].Length;
            if (tile < Layout.Count - 1)
            {
                // tile_size_minus_1, little-endian.
                for (var b = 0; b < TileSizeBytes; b++)
                    destination[at++] = (byte)((length - 1) >> (8 * b));
            }

            _tiles[tile].WriteTile(destination.Slice(at, length));
            at += length;
        }
    }

    /// <summary>Gives back to the pool what the last frame took.</summary>
    public void Release()
    {
        foreach (var tile in _tiles)
            tile.Release();
        _frame.Release();
        _deblocked.Release();
        Cdef.Release();
        Restoration.Release();
    }

    // The tile's first 4×4 row and column, and one past its last, in raster order.
    private (int RowStart, int ColStart, int RowEnd, int ColEnd) Bounds(int tile)
    {
        var row = tile / Layout.Cols;
        var col = tile % Layout.Cols;
        var rowStart = row * Layout.TileHeight * 16;
        var colStart = col * Layout.TileWidth * 16;
        return (rowStart, colStart, Math.Min(rowStart + (Layout.TileHeight * 16), _frame.MiRows),
            Math.Min(colStart + (Layout.TileWidth * 16), _frame.MiCols));
    }
}
