// Follows rav1e (BSD-2-Clause, Copyright (c) 2017-2023 the rav1e contributors): see THIRD-PARTY-NOTICES.md.
using System.Runtime.ExceptionServices;

namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     Codes one tile of a key frame. Each 64×64 superblock is searched first, every square from 32×32 down coded whole or
///     split as rate plus distortion decides, each block's prediction and transform chosen the same way; then the chosen
///     blocks are written. The encoder keeps the reconstruction the decoder will make, so every prediction starts from it.
/// </summary>
/// <remarks>
///     A tile reads nothing outside itself: its symbols start from the default CDFs, its coefficient contexts start
///     cleared, and a neighbour across its edge counts as unavailable, as the decoder counts it. So the tiles of a frame
///     are coded at the same time, each by its own instance (<see cref="Av1FrameEncoder" />), on the shared
///     <see cref="Av1Frame" />.
/// </remarks>
internal sealed partial class Av1TileEncoder : IThreadPoolWorkItem
{
    private const int PartitionNone = 0;
    private const int PartitionSplit = 3;

    // The most 4×4 columns a tile has: MAX_TILE_WIDTH, 4,096 samples.
    private const int MostTileMi = 4096 >> 2;

    private readonly Av1CdfContext _cdfs = new();
    private readonly Av1SymbolRecord _record = new();
    private readonly Av1RangeEncoder _writer = new();
    private readonly ushort[] _gathered = new ushort[2];

    // The frame's, for the tile being coded.
    private Av1Planes _source = null!;
    private Av1Planes _recon = null!;

    // A monochrome frame has no chroma: no block codes a chroma mode or residual (HasChroma is 0).
    private bool _monochrome;
    private int _miCols;
    private int _miRows;
    private int _dcStep;
    private int _acStep;
    private double _lambda;
    private byte[] _modes = [];
    private bool[] _skips = [];
    private byte[] _sizes = [];
    private byte[] _txTypes = [];
    private byte[] _txSizes = [];
    private byte[] _uvModes = [];
    private byte[] _segments = [];
    private Av1Segmentation _segmentation = null!;
    private int _blockCols;

    // The tile, in 4×4 units: its first row and column, and one past its last.
    private int _rowStart;
    private int _colStart;
    private int _rowEnd;
    private int _colEnd;

    // A tile queued to the thread pool: its frame, and what it signals when done.
    private Av1Frame _queuedFrame = null!;
    private CountdownEvent _done = null!;
    private ExceptionDispatchInfo? _failure;

    public Av1TileEncoder()
    {
        // The above contexts span the tile's width; the left ones one superblock, since they are cleared at each.
        _aboveContext[0] = new byte[MostTileMi];
        _leftContext[0] = new byte[16];
        for (var plane = 1; plane < 3; plane++)
        {
            _aboveContext[plane] = new byte[MostTileMi >> 1];
            _leftContext[plane] = new byte[8];
        }
    }

    /// <summary>The length of the tile <see cref="Write" /> last wrote.</summary>
    public int Length { get; private set; }

    /// <summary>
    ///     Codes the tile from 4×4 row <paramref name="rowStart" /> and column <paramref name="colStart" /> up to (not
    ///     including) <paramref name="rowEnd" /> and <paramref name="colEnd" />, writing its reconstruction and block maps into
    ///     <paramref name="frame" /> and keeping its symbols; once the frame's loop filters are chosen, <see cref="Write" />
    ///     writes them, and <see cref="WriteTile" /> gives the bytes.
    /// </summary>
    public void Encode(Av1Frame frame, int rowStart, int colStart, int rowEnd, int colEnd)
    {
        _source = frame.Source;
        _recon = frame.Recon;
        _monochrome = frame.Source.Monochrome;
        _miCols = frame.MiCols;
        _miRows = frame.MiRows;
        _dcStep = frame.DcStep;
        _acStep = frame.AcStep;
        _lambda = frame.Lambda;
        _modes = frame.Modes;
        _skips = frame.Skips;
        _sizes = frame.Sizes;
        _txTypes = frame.TxTypes;
        _txSizes = frame.TxSizes;
        _uvModes = frame.UvModes;
        _segments = frame.Segments;
        _segmentation = frame.Segmentation;
        _blockCols = frame.BlockCols;
        _rowStart = rowStart;
        _colStart = colStart;
        _rowEnd = rowEnd;
        _colEnd = colEnd;
        _cdfs.Reset(frame.BaseQIndex);
        _record.Reset();

        // clear_above_context() at the start of the tile.
        foreach (var above in _aboveContext)
            above.AsSpan().Clear();
        for (var r = rowStart; r < rowEnd; r += 16)
        {
            // clear_left_context() at the start of each superblock row.
            foreach (var left in _leftContext)
                left.AsSpan().Clear();
            for (var c = colStart; c < colEnd; c += 16)
            {
                // The search leaves the contexts as its choice left them; the writing starts from where the search did.
                SaveContexts(_superblock, r, c, 64);
                Search(r, c, 4);
                RestoreContexts(_superblock, r, c, 64);
                _record.BeginSuperblock();
                WritePartition(r, c, 4);
            }
        }
    }

    /// <summary>
    ///     Writes the symbols <see cref="Encode" /> kept: before each superblock the restoration units whose top-left
    ///     corner it holds, as <paramref name="restoration" /> chose them; inside it, its CDEF index, its preset in
    ///     <paramref name="cdef" />, after the first of its blocks that codes coefficients (<c>read_cdef</c>).
    /// </summary>
    public void Write(Av1CdefSearch cdef, Av1RestorationSearch restoration)
    {
        _writer.Reset();
        _cdfs.ResetRestoration();
        for (var plane = 0; plane < 3; plane++)
        {
            Av1RestorationCoder.Reset(
                _wienerReference.AsSpan(plane * Av1RestorationCoder.WienerValues, Av1RestorationCoder.WienerValues),
                _sgrReference.AsSpan(plane * Av1RestorationCoder.SelfGuidedValues, Av1RestorationCoder.SelfGuidedValues));
        }
        var superblock = 0;
        for (var r = _rowStart; r < _rowEnd; r += 16)
        {
            for (var c = _colStart; c < _colEnd; c += 16, superblock++)
            {
                if (restoration.Restores)
                    WriteRestoration(restoration, r, c);
                _writer.Replay(_record.BeforeCdef(superblock));
                if (!_record.HasCdef(superblock))
                    continue;
                _writer.Literal(cdef.Bits, (uint)cdef.PresetOf(r >> 4, c >> 4));
                _writer.Replay(_record.AfterCdef(superblock));
            }
        }

        Length = _writer.Finish();
    }

    /// <summary>Sets the tile <see cref="Execute" /> codes on a pool thread, and the event it signals when done.</summary>
    public void Queue(Av1Frame frame, int rowStart, int colStart, int rowEnd, int colEnd, CountdownEvent done)
    {
        _queuedFrame = frame;
        _rowStart = rowStart;
        _colStart = colStart;
        _rowEnd = rowEnd;
        _colEnd = colEnd;
        _done = done;
        _failure = null;
    }

    /// <summary>Codes the queued tile; a failure is kept for <see cref="ThrowIfFailed" /> on the thread that waits.</summary>
    public void Execute()
    {
        try
        {
            Encode(_queuedFrame, _rowStart, _colStart, _rowEnd, _colEnd);
        }
        catch (Exception exception)
        {
            // An exception escaping a thread-pool work item ends the process: it is rethrown where the frame waits.
            _failure = ExceptionDispatchInfo.Capture(exception);
        }
        finally
        {
            _done.Signal();
        }
    }

    /// <summary>Rethrows, with its stack, what the queued tile threw.</summary>
    public void ThrowIfFailed() => _failure?.Throw();

    /// <summary>The tile <see cref="Encode" /> coded, into <paramref name="destination" />, as long as its length.</summary>
    public void WriteTile(Span<byte> destination) => _writer.WriteTo(destination);

    /// <summary>Gives back to the pool what the last tile took, and lets go of its frame.</summary>
    public void Release()
    {
        _writer.Release();
        _record.Release();
        _modes = [];
        _skips = [];
        _sizes = [];
        _txTypes = [];
        _txSizes = [];
        _uvModes = [];
        _segments = [];
        _segmentation = null!;
        _source = null!;
        _recon = null!;
        _queuedFrame = null!;
        _done = null!;
    }

    // Whether the 4×4 row above r, and the column left of c, are inside the tile: AvailU and AvailL.
    private bool HasAbove(int r) => r > _rowStart;

    private bool HasLeft(int c) => c > _colStart;

    // decode_partition() for the blocks the search chose: a square is coded whole where its 8×8 block maps say a block
    // of its size starts there. log2 is the block's width in 4×4 units as a power of two: 4 for 64×64, 1 for 8×8.
    private void WritePartition(int r, int c, int log2)
    {
        if (r >= _miRows || c >= _miCols)
            return;
        var half = 1 << (log2 - 1);
        var hasRows = r + half < _miRows;
        var hasCols = c + half < _miCols;
        if (log2 == 1)
        {
            // An 8×8 block starts on an even 4×4 row and column, and MiRows and MiCols are even: it always has both halves.
            _record.Symbol(PartitionNone, _cdfs.PartitionW8(PartitionContext(r, c, log2)));
            WriteBlock(r, c, 8);
            return;
        }

        var whole = hasRows && hasCols && _sizes[Unit(r, c)] == log2 - 1;
        if (hasRows && hasCols)
            _record.Symbol(whole ? PartitionNone : PartitionSplit, _cdfs.Partition(log2 - 2, PartitionContext(r, c, log2)));
        else if (hasCols)
            _record.Symbol(1, Gathered(_cdfs.Partition(log2 - 2, PartitionContext(r, c, log2)), VerticalAlike));
        else if (hasRows)
            _record.Symbol(1, Gathered(_cdfs.Partition(log2 - 2, PartitionContext(r, c, log2)), HorizontalAlike));

        if (whole)
        {
            WriteBlock(r, c, 4 << log2);
            return;
        }

        WritePartition(r, c, log2 - 1);
        WritePartition(r, c + half, log2 - 1);
        WritePartition(r + half, c, log2 - 1);
        WritePartition(r + half, c + half, log2 - 1);
    }

    // The block the search chose, coded again in its mode: the same reconstruction, now written.
    private void WriteBlock(int r, int c, int n)
    {
        var writer = _record;
        var unit = Unit(r, c);
        Block(ref writer, r, c, n, _modes[unit], _txTypes[unit], _uvModes[unit], 4 << _txSizes[unit]);
    }

    // The 8×8 block map index of 4×4 row r and column c.
    private int Unit(int r, int c) => ((r >> 1) * _blockCols) + (c >> 1);

    // A neighbour counts when it exists and is narrower (above) or shorter (left) than the block: Mi_Width_Log2 of the
    // block above and Mi_Height_Log2 of the block to the left against the block's own.
    private int PartitionContext(int r, int c, int log2)
    {
        var unit = Unit(r, c);
        var above = HasAbove(r) && _sizes[unit - _blockCols] + 1 < log2;
        var left = HasLeft(c) && _sizes[unit - 1] + 1 < log2;
        return (left ? 2 : 0) + (above ? 1 : 0);
    }

    // The partitions split_or_horz (VERT, SPLIT, HORZ_A, VERT_A, VERT_B, VERT_4) and split_or_vert (HORZ, SPLIT, HORZ_A,
    // HORZ_B, VERT_A, HORZ_4) fold into the probability of SPLIT.
    private static ReadOnlySpan<byte> VerticalAlike => [2, 3, 4, 6, 7, 9];

    private static ReadOnlySpan<byte> HorizontalAlike => [1, 3, 4, 5, 6, 8];

    // A two-symbol CDF, rebuilt for each read so its adaptation is lost, whose second symbol has the summed probability
    // of the listed partitions. The last partition's probability is measured against zero, as the specification and
    // libaom measure it, not against the count cell that follows it here: rav1e subtracts the count, and a decoder then
    // reads another symbol from the stream (a 100×70 frame failed to decode until this followed the specification).
    private Span<ushort> Gathered(Span<ushort> partition, ReadOnlySpan<byte> types)
    {
        var sum = 0;
        foreach (var type in types)
            sum += (type > 0 ? partition[type - 1] : 32768) - (type < partition.Length - 1 ? partition[type] : 0);
        _gathered[0] = (ushort)sum;
        _gathered[1] = 0;
        return _gathered;
    }
}
