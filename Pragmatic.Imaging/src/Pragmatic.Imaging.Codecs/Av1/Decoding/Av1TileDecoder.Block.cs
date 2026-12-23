// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>One coding block, <c>parse_decode_block</c>: its place in the frame, then what it codes in libaom's order.</summary>
internal sealed partial class Av1TileDecoder
{
    private Av1ModeInfo _mi = new();
    private Av1ModeInfo? _aboveMi;
    private Av1ModeInfo? _leftMi;
    private int _miRow;
    private int _miCol;
    private int _bw;
    private int _bh;
    private bool _upAvailable;
    private bool _leftAvailable;
    private bool _chromaRef;
    private bool _chromaUpAvailable;
    private bool _chromaLeftAvailable;
    private Av1ModeInfo? _chromaAboveMi;
    private Av1ModeInfo? _chromaLeftMi;
    private int _mbToTopEdge;
    private int _mbToBottomEdge;
    private int _mbToLeftEdge;
    private int _mbToRightEdge;
    private readonly int[] _aboveContext = new int[3];
    private readonly int[] _leftContext = new int[3];

    private void DecodeBlock(int miRow, int miCol, int partition, int bsize)
    {
        _mi = new Av1ModeInfo { BlockSize = bsize, Partition = partition };
        _miRow = miRow;
        _miCol = miCol;
        _bw = Av1Blocks.MiWide[bsize];
        _bh = Av1Blocks.MiHigh[bsize];
        var xMis = Math.Min(_bw, _miCols - miCol);
        var yMis = Math.Min(_bh, _miRows - miRow);
        for (var y = 0; y < yMis; y++)
            _grid.AsSpan((miRow + y) * _miCols + miCol, xMis).Fill(_mi);
        SetEntropyContext();
        SetMiRowCol();

        ReadIntraFrameModeInfo();
        if (bsize >= Av1Blocks.Block8X8 && (_ssx != 0 || _ssy != 0)
            && Av1Blocks.Subsampled(bsize, _ssx, _ssy) == Av1Blocks.Invalid)
            throw new ImageDecodeException("An AV1 block size is invalid with the stream's chroma subsampling.");

        DecodePaletteTokens();
        ReadBlockTxSize();
        ReportBlock();
        if (_mi.Skip)
            ResetEntropyContext();
        DecodeTokens();
    }

    /// <summary><c>set_entropy_context</c>: a 4-pixel-wide or high block at an odd position shares its chroma context with its neighbour.</summary>
    private void SetEntropyContext()
    {
        var rowOffset = _miRow;
        var colOffset = _miCol;
        for (var plane = 0; plane < _planes; plane++)
        {
            var ssx = plane == 0 ? 0 : _ssx;
            var ssy = plane == 0 ? 0 : _ssy;
            if (ssy != 0 && (_miRow & 1) != 0 && _bh == 1)
                rowOffset = _miRow - 1;
            if (ssx != 0 && (_miCol & 1) != 0 && _bw == 1)
                colOffset = _miCol - 1;
            _aboveContext[plane] = colOffset >> ssx;
            _leftContext[plane] = (rowOffset & (MaxMib - 1)) >> ssy;
        }
    }

    /// <summary><c>set_mi_row_col</c>.</summary>
    private void SetMiRowCol()
    {
        _mbToTopEdge = -(_miRow * 4 * 8);
        _mbToBottomEdge = (_miRows - _bh - _miRow) * 4 * 8;
        _mbToLeftEdge = -(_miCol * 4 * 8);
        _mbToRightEdge = (_miCols - _bw - _miCol) * 4 * 8;
        _upAvailable = _miRow > _tileRowStart;
        _leftAvailable = _miCol > _tileColStart;
        _aboveMi = _upAvailable ? _grid[(_miRow - 1) * _miCols + _miCol] : null;
        _leftMi = _leftAvailable ? _grid[_miRow * _miCols + _miCol - 1] : null;
        var ssx = _planes > 1 ? _ssx : 1;
        var ssy = _planes > 1 ? _ssy : 1;
        _chromaRef = ((_miRow & 1) != 0 || (_bh & 1) == 0 || ssy == 0)
            && ((_miCol & 1) != 0 || (_bw & 1) == 0 || ssx == 0);

        // A chroma block of 4-wide or high luma blocks starts one unit up or left, so its neighbours are further away.
        _chromaUpAvailable = ssy != 0 && _bh < 2 ? _miRow - 1 > _tileRowStart : _upAvailable;
        _chromaLeftAvailable = ssx != 0 && _bw < 2 ? _miCol - 1 > _tileColStart : _leftAvailable;
        _chromaAboveMi = null;
        _chromaLeftMi = null;
        if (!_chromaRef)
            return;
        var baseRow = _miRow - (_miRow & ssy);
        var baseCol = _miCol - (_miCol & ssx);
        if (_chromaUpAvailable && baseCol + ssx < _miCols)
            _chromaAboveMi = _grid[(baseRow - 1) * _miCols + baseCol + ssx];
        if (_chromaLeftAvailable && baseRow + ssy < _miRows)
            _chromaLeftMi = _grid[(baseRow + ssy) * _miCols + baseCol - 1];
    }

    /// <summary>The record libaom's dump prints once the transform size is read.</summary>
    private void ReportBlock()
    {
        Span<int> deltaLf = stackalloc int[4];
        var count = 0;
        if (_frame.DeltaQPresent && _frame.DeltaLfPresent)
        {
            if (_frame.DeltaLfMulti)
            {
                count = _planes > 1 ? 4 : 2;
                _deltaLf.AsSpan(0, count).CopyTo(deltaLf);
            }
            else
            {
                deltaLf[0] = _deltaLfFromBase;
                count = 1;
            }

            _deltaLf.CopyTo(_mi.DeltaLf, 0);
            _mi.DeltaLfFromBase = _deltaLfFromBase;
        }

        _observer.Block(_miRow, _miCol, _mi, _chromaRef && _planes > 1, deltaLf[..count]);
    }

    /// <summary><c>av1_reset_entropy_context</c>: a skipped block codes no coefficients, so its contexts are zero.</summary>
    private void ResetEntropyContext()
    {
        var planes = _chromaRef ? _planes : 1;
        for (var plane = 0; plane < planes; plane++)
        {
            var ssx = plane == 0 ? 0 : _ssx;
            var ssy = plane == 0 ? 0 : _ssy;
            var planeBsize = Av1Blocks.Subsampled(_mi.BlockSize, ssx, ssy);
            _aboveEntropy[plane].AsSpan(_aboveContext[plane], Av1Blocks.MiWide[planeBsize]).Clear();
            _leftEntropy[plane].AsSpan(_leftContext[plane], Av1Blocks.MiHigh[planeBsize]).Clear();
        }
    }
}
