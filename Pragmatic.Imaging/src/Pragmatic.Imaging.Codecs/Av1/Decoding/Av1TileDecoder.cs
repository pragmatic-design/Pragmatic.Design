// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     Reads the syntax of a key frame's tiles, libaom's <c>decode_tile</c> and what it calls, and tells an observer each
///     element. The frame-wide state (the mode info grid, the segment and transform type maps, the above contexts) lives
///     here; the fields named after <c>MACROBLOCKD</c> describe the block being read.
/// </summary>
internal sealed partial class Av1TileDecoder
{
    private const int MaxMib = 32;

    private readonly Av1SequenceHeader _sequence;
    private readonly Av1FrameHeader _frame;
    private readonly IAv1SyntaxObserver _observer;
    private readonly Av1SymbolDecoder _reader = new();
    private readonly Av1CdfContext _cdf = new();
    private readonly int _miRows;
    private readonly int _miCols;
    private readonly int _planes;
    private readonly int _ssx;
    private readonly int _ssy;
    private readonly int _sbSize;
    private readonly int _mibSize;
    private readonly int _mibSizeLog2;

    private readonly Av1ModeInfo?[] _grid;
    private readonly byte[] _segmentMap;
    private readonly byte[] _txTypeMap;
    private readonly int _txTypeStride;
    private readonly byte[][] _aboveEntropy = new byte[3][];
    private readonly byte[] _abovePartition;
    private readonly byte[] _aboveTxfm;
    private readonly byte[][] _leftEntropy = [new byte[MaxMib], new byte[MaxMib], new byte[MaxMib]];
    private readonly byte[] _leftPartition = new byte[MaxMib];
    private readonly byte[] _leftTxfm = new byte[MaxMib];

    private int _tileRowStart;
    private int _tileRowEnd;
    private int _tileColStart;
    private int _tileColEnd;
    private int _currentBaseQIndex;
    private readonly int[] _deltaLf = new int[4];
    private int _deltaLfFromBase;
    private readonly bool[] _cdefTransmitted = new bool[4];

    /// <summary>Reads the syntax, and reconstructs the frame before its loop filters into <paramref name="picture" /> when given one.</summary>
    public Av1TileDecoder(Av1SequenceHeader sequence, Av1FrameHeader frame, IAv1SyntaxObserver observer, Av1Frame? picture = null)
    {
        _sequence = sequence;
        _frame = frame;
        _observer = observer;
        _picture = picture;
        if (picture is not null)
            _cfl = new Av1ChromaFromLuma(sequence.SubsamplingX, sequence.SubsamplingY);
        _miRows = frame.MiRows;
        _miCols = frame.MiCols;
        _planes = sequence.Planes;
        _ssx = sequence.SubsamplingX;
        _ssy = sequence.SubsamplingY;
        _sbSize = sequence.SuperblockSize == 128 ? Av1Blocks.Block128X128 : Av1Blocks.Block64X64;
        _mibSize = Av1Blocks.MiWide[_sbSize];
        _mibSizeLog2 = Av1Blocks.MiWideLog2[_sbSize];
        _grid = new Av1ModeInfo?[_miRows * _miCols];
        _segmentMap = new byte[_miRows * _miCols];
        // A 64-point transform at the frame's edge marks its type past the last column and row, as libaom's map,
        // whose stride is aligned to the superblock, allows.
        _txTypeStride = (_miCols + MaxMib - 1) & ~(MaxMib - 1);
        _txTypeMap = new byte[_txTypeStride * ((_miRows + MaxMib - 1) & ~(MaxMib - 1))];
        var alignedCols = ((_miCols + MaxMib - 1) & ~(MaxMib - 1)) + MaxMib;
        for (var plane = 0; plane < 3; plane++)
            _aboveEntropy[plane] = new byte[alignedCols];
        _abovePartition = new byte[alignedCols];
        _aboveTxfm = new byte[alignedCols];
    }

    /// <summary>The mode info of each 4x4 unit, row by row, which the loop filters read once the tiles are decoded.</summary>
    public Av1ModeInfo?[] Grid => _grid;

    /// <summary>Reads every tile of <paramref name="obus" />, whose tile ranges index <paramref name="buffer" />.</summary>
    public void DecodeTiles(byte[] buffer, Av1Obus obus)
    {
        var tiles = obus.Tiles;
        if (tiles.Length != _frame.TileCols * _frame.TileRows)
            throw new ImageDecodeException("The AV1 frame does not carry one tile per tile of its grid.");
        for (var row = 0; row < _frame.TileRows; row++)
        for (var col = 0; col < _frame.TileCols; col++)
        {
            var (start, length) = tiles[row * _frame.TileCols + col].GetOffsetAndLength(buffer.Length);
            DecodeTile(buffer, start, length, row, col);
        }
    }

    private void DecodeTile(byte[] buffer, int start, int length, int tileRow, int tileCol)
    {
        _tileRowStart = _frame.TileRowStarts[tileRow] << _mibSizeLog2;
        _tileRowEnd = Math.Min(_frame.TileRowStarts[tileRow + 1] << _mibSizeLog2, _miRows);
        _tileColStart = _frame.TileColStarts[tileCol] << _mibSizeLog2;
        _tileColEnd = Math.Min(_frame.TileColStarts[tileCol + 1] << _mibSizeLog2, _miCols);
        _currentBaseQIndex = _frame.BaseQIndex;
        _cdf.Reset(_frame.BaseQIndex);
        _reader.Init(buffer, start, length, !_frame.DisableCdfUpdate);

        ZeroAboveContext();
        Array.Clear(_deltaLf);
        _deltaLfFromBase = 0;
        ResetRestorationReferences();

        for (var miRow = _tileRowStart; miRow < _tileRowEnd; miRow += _mibSize)
        {
            ZeroLeftContext();
            for (var miCol = _tileColStart; miCol < _tileColEnd; miCol += _mibSize)
            {
                DecodePartition(miRow, miCol, _sbSize);
                if (_reader.HasOverflowed)
                    throw new ImageDecodeException("An AV1 tile ends before its last superblock.");
            }
        }

        if (!_reader.TrailingBitsAreValid())
            throw new ImageDecodeException("An AV1 tile does not end with its trailing bits.");
    }

    /// <summary><c>av1_zero_above_context</c>.</summary>
    private void ZeroAboveContext()
    {
        var width = _tileColEnd - _tileColStart;
        var aligned = (width + _mibSize - 1) & ~(_mibSize - 1);
        _aboveEntropy[0].AsSpan(_tileColStart, aligned).Clear();
        if (_planes > 1)
        {
            _aboveEntropy[1].AsSpan(_tileColStart >> _ssx, aligned >> _ssx).Clear();
            _aboveEntropy[2].AsSpan(_tileColStart >> _ssx, aligned >> _ssx).Clear();
        }

        _abovePartition.AsSpan(_tileColStart, aligned).Clear();
        _aboveTxfm.AsSpan(_tileColStart, aligned).Fill(64);
    }

    /// <summary><c>av1_zero_left_context</c>.</summary>
    private void ZeroLeftContext()
    {
        foreach (var left in _leftEntropy)
            Array.Clear(left);
        Array.Clear(_leftPartition);
        _leftTxfm.AsSpan().Fill(64);
    }

    private bool Lossless => _frame.SegmentLossless[_mi.SegmentId];
}
