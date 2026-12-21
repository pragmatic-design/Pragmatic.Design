// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     The vector of an intra block copy block, <c>read_intrabc_info</c>: a reference from the neighbours' vectors
///     (<c>setup_ref_mv_list</c> for the intra frame), a coded difference, and the checks that the source is already
///     decoded and inside the tile.
/// </summary>
internal sealed partial class Av1TileDecoder
{
    private const int StackSize = 8;
    private const int RefCatLevel = 640;
    private const int MvBorder = 16 << 3;

    private readonly int[] _stackRow = new int[StackSize];
    private readonly int[] _stackCol = new int[StackSize];
    private readonly int[] _stackWeight = new int[StackSize];
    private int _stackCount;

    private void ReadIntrabcVector()
    {
        FindReferenceVectors(out var nearestRow, out var nearestCol, out var nearRow, out var nearCol);
        int refRow, refCol;
        if (nearestRow != 0 || nearestCol != 0)
        {
            refRow = nearestRow;
            refCol = nearestCol;
        }
        else
        {
            refRow = nearRow;
            refCol = nearCol;
        }

        if (refRow == 0 && refCol == 0)
        {
            if (_miRow - _mibSize < _tileRowStart)
            {
                refRow = 0;
                refCol = (-4 * _mibSize - 256) * 8;
            }
            else
            {
                refRow = -4 * _mibSize * 8;
                refCol = 0;
            }
        }

        var valid = (refCol & 7) == 0 && (refRow & 7) == 0;
        refCol = (refCol >> 3) * 8;
        refRow = (refRow >> 3) * 8;

        var joint = _reader.Symbol(_cdf.DvJoints(), 4);
        var row = refRow + (joint is 2 or 3 ? ReadMvComponent(0) : 0);
        var col = refCol + (joint is 1 or 3 ? ReadMvComponent(1) : 0);
        _mi.MvRow = (row >> 3) * 8;
        _mi.MvCol = (col >> 3) * 8;
        const int limit = 1 << 14;
        valid = valid && _mi.MvRow > -limit && _mi.MvRow < limit && _mi.MvCol > -limit && _mi.MvCol < limit
            && IsDvValid(_mi.MvRow, _mi.MvCol);
        if (!valid)
            throw new ImageDecodeException("An AV1 intra block copy vector points outside what is already decoded.");
    }

    /// <summary><c>read_mv_component</c> at integer precision.</summary>
    private int ReadMvComponent(int component)
    {
        var negative = _reader.Flag(_cdf.DvSign(component));
        var mvClass = _reader.Symbol(_cdf.DvClasses(component), 11);
        int magnitude, integer;
        if (mvClass == 0)
        {
            integer = _reader.Symbol(_cdf.DvClass0(component), 2);
            magnitude = 0;
        }
        else
        {
            integer = 0;
            for (var i = 0; i < mvClass; i++)
                integer |= _reader.Symbol(_cdf.DvBits(component, i), 2) << i;
            magnitude = 2 << (mvClass + 2);
        }

        magnitude += ((integer << 3) | (3 << 1) | 1) + 1;
        return negative ? -magnitude : magnitude;
    }

    /// <summary><c>av1_is_dv_valid</c>.</summary>
    private bool IsDvValid(int dvRow, int dvCol)
    {
        var bw = Av1Blocks.Wide(_mi.BlockSize);
        var bh = Av1Blocks.High(_mi.BlockSize);
        var srcTop = _miRow * 4 * 8 + dvRow;
        var tileTop = _tileRowStart * 4 * 8;
        var srcLeft = _miCol * 4 * 8 + dvCol;
        var tileLeft = _tileColStart * 4 * 8;
        var srcBottom = (_miRow * 4 + bh) * 8 + dvRow;
        var srcRight = (_miCol * 4 + bw) * 8 + dvCol;
        if (srcTop < tileTop || srcLeft < tileLeft || srcBottom > _tileRowEnd * 4 * 8 || srcRight > _tileColEnd * 4 * 8)
            return false;
        if (_chromaRef && _planes > 1)
        {
            if (bw < 8 && _ssx != 0 && srcLeft < tileLeft + 4 * 8)
                return false;
            if (bh < 8 && _ssy != 0 && srcTop < tileTop + 4 * 8)
                return false;
        }

        const int delaySb64 = 256 / 64;
        var activeSbRow = _miRow >> _mibSizeLog2;
        var activeSb64Col = (_miCol * 4) >> 6;
        var sbSize = _mibSize * 4;
        var srcSbRow = ((srcBottom >> 3) - 1) / sbSize;
        var srcSb64Col = ((srcRight >> 3) - 1) >> 6;
        var sb64PerRow = ((_tileColEnd - _tileColStart - 1) >> 4) + 1;
        var activeSb64 = activeSbRow * sb64PerRow + activeSb64Col;
        var srcSb64 = srcSbRow * sb64PerRow + srcSb64Col;
        if (srcSb64 >= activeSb64 - delaySb64)
            return false;
        var gradient = 1 + delaySb64 + (sbSize > 64 ? 1 : 0);
        var wavefrontOffset = gradient * (activeSbRow - srcSbRow);
        return srcSbRow <= activeSbRow && srcSb64Col < activeSb64Col - delaySb64 + wavefrontOffset;
    }

    /// <summary>
    ///     <c>av1_find_mv_refs</c> for the intra frame then <c>av1_find_best_ref_mvs</c>: no temporal candidates and no
    ///     extension, since a key frame has no other reference.
    /// </summary>
    private void FindReferenceVectors(out int nearestRow, out int nearestCol, out int nearRow, out int nearCol)
    {
        _stackCount = 0;
        var bs = Math.Max(_bw, _bh);
        var hasTopRight = HasTopRight(bs);
        var rowAdjust = _bh < 2 && (_miRow & 1) != 0 ? 1 : 0;
        var colAdjust = _bw < 2 && (_miCol & 1) != 0 ? 1 : 0;
        int maxRowOffset = 0, maxColOffset = 0, processedRows = 0, processedCols = 0;
        if (_upAvailable)
        {
            maxRowOffset = (_bh < 2 ? -4 : -6) + rowAdjust;
            maxRowOffset = Math.Clamp(maxRowOffset, _tileRowStart - _miRow, _tileRowEnd - _miRow - 1);
        }

        if (_leftAvailable)
        {
            maxColOffset = (_bw < 2 ? -4 : -6) + colAdjust;
            maxColOffset = Math.Clamp(maxColOffset, _tileColStart - _miCol, _tileColEnd - _miCol - 1);
        }

        if (Math.Abs(maxRowOffset) >= 1)
            ScanRow(-1, maxRowOffset, ref processedRows);
        if (Math.Abs(maxColOffset) >= 1)
            ScanCol(-1, maxColOffset, ref processedCols);
        if (hasTopRight)
            ScanBlock(-1, _bw);
        var nearestCount = _stackCount;
        for (var i = 0; i < nearestCount; i++)
            _stackWeight[i] += RefCatLevel;
        ScanBlock(-1, -1);
        for (var idx = 2; idx <= 3; idx++)
        {
            var rowOffset = -(idx << 1) + 1 + rowAdjust;
            var colOffset = -(idx << 1) + 1 + colAdjust;
            if (Math.Abs(rowOffset) <= Math.Abs(maxRowOffset) && Math.Abs(rowOffset) > processedRows)
                ScanRow(rowOffset, maxRowOffset, ref processedRows);
            if (Math.Abs(colOffset) <= Math.Abs(maxColOffset) && Math.Abs(colOffset) > processedCols)
                ScanCol(colOffset, maxColOffset, ref processedCols);
        }

        SortStack(0, nearestCount);
        SortStack(nearestCount, _stackCount);

        var width = _bw * 4 * 8;
        var height = _bh * 4 * 8;
        for (var i = 0; i < _stackCount; i++)
        {
            _stackCol[i] = Math.Clamp(_stackCol[i], _mbToLeftEdge - width - MvBorder, _mbToRightEdge + width + MvBorder);
            _stackRow[i] = Math.Clamp(_stackRow[i], _mbToTopEdge - height - MvBorder, _mbToBottomEdge + height + MvBorder);
        }

        nearestRow = LowerPrecision(_stackCount > 0 ? _stackRow[0] : 0);
        nearestCol = LowerPrecision(_stackCount > 0 ? _stackCol[0] : 0);
        nearRow = LowerPrecision(_stackCount > 1 ? _stackRow[1] : 0);
        nearCol = LowerPrecision(_stackCount > 1 ? _stackCol[1] : 0);
    }

    /// <summary><c>lower_mv_precision</c> without high precision: odd components move one toward zero.</summary>
    private static int LowerPrecision(int component) =>
        (component & 1) == 0 ? component : component + (component > 0 ? -1 : 1);

    /// <summary>The bubble sort of <c>setup_ref_mv_list</c>, by descending weight, stable.</summary>
    private void SortStack(int start, int end)
    {
        var length = end;
        while (length > start)
        {
            var lastSwap = start;
            for (var i = start + 1; i < length; i++)
            {
                if (_stackWeight[i - 1] >= _stackWeight[i])
                    continue;
                (_stackRow[i - 1], _stackRow[i]) = (_stackRow[i], _stackRow[i - 1]);
                (_stackCol[i - 1], _stackCol[i]) = (_stackCol[i], _stackCol[i - 1]);
                (_stackWeight[i - 1], _stackWeight[i]) = (_stackWeight[i], _stackWeight[i - 1]);
                lastSwap = i;
            }

            length = lastSwap;
        }
    }

    /// <summary><c>scan_row_mbmi</c>.</summary>
    private void ScanRow(int rowOffset, int maxRowOffset, ref int processedRows)
    {
        var end = Math.Min(Math.Min(_bw, _miCols - _miCol), 16);
        var colOffset = 0;
        if (Math.Abs(rowOffset) > 1)
        {
            colOffset = 1;
            if ((_miCol & 1) != 0 && _bw < 2)
                colOffset--;
        }

        var useStep16 = _bw >= 16;
        for (var i = 0; i < end;)
        {
            var candidate = _grid[(_miRow + rowOffset) * _miCols + _miCol + colOffset + i]!;
            var candidateWide = (int)Av1Blocks.MiWide[candidate.BlockSize];
            var length = Math.Min(_bw, candidateWide);
            if (useStep16)
                length = Math.Max(4, length);
            else if (Math.Abs(rowOffset) > 1)
                length = Math.Max(length, 2);
            var weight = 2;
            if (_bw >= 2 && _bw <= candidateWide)
            {
                var increment = Math.Min(-maxRowOffset + rowOffset + 1, Av1Blocks.MiHigh[candidate.BlockSize]);
                weight = Math.Max(weight, increment);
                processedRows = increment - rowOffset - 1;
            }

            AddCandidate(candidate, length * weight);
            i += length;
        }
    }

    /// <summary><c>scan_col_mbmi</c>.</summary>
    private void ScanCol(int colOffset, int maxColOffset, ref int processedCols)
    {
        var end = Math.Min(Math.Min(_bh, _miRows - _miRow), 16);
        var rowOffset = 0;
        if (Math.Abs(colOffset) > 1)
        {
            rowOffset = 1;
            if ((_miRow & 1) != 0 && _bh < 2)
                rowOffset--;
        }

        var useStep16 = _bh >= 16;
        for (var i = 0; i < end;)
        {
            var candidate = _grid[(_miRow + rowOffset + i) * _miCols + _miCol + colOffset]!;
            var candidateHigh = (int)Av1Blocks.MiHigh[candidate.BlockSize];
            var length = Math.Min(_bh, candidateHigh);
            if (useStep16)
                length = Math.Max(4, length);
            else if (Math.Abs(colOffset) > 1)
                length = Math.Max(length, 2);
            var weight = 2;
            if (_bh >= 2 && _bh <= candidateHigh)
            {
                var increment = Math.Min(-maxColOffset + colOffset + 1, Av1Blocks.MiWide[candidate.BlockSize]);
                weight = Math.Max(weight, increment);
                processedCols = increment - colOffset - 1;
            }

            AddCandidate(candidate, length * weight);
            i += length;
        }
    }

    /// <summary><c>scan_blk_mbmi</c>.</summary>
    private void ScanBlock(int rowOffset, int colOffset)
    {
        var row = _miRow + rowOffset;
        var col = _miCol + colOffset;
        if (row < _tileRowStart || col < _tileColStart || row >= _tileRowEnd || col >= _tileColEnd)
            return;
        AddCandidate(_grid[row * _miCols + col]!, 4);
    }

    /// <summary><c>add_ref_mv_candidate</c> for a single reference: only blocks that copy carry a vector.</summary>
    private void AddCandidate(Av1ModeInfo candidate, int weight)
    {
        if (!candidate.UseIntrabc)
            return;
        for (var i = 0; i < _stackCount; i++)
        {
            if (_stackRow[i] != candidate.MvRow || _stackCol[i] != candidate.MvCol)
                continue;
            _stackWeight[i] += weight;
            return;
        }

        if (_stackCount == StackSize)
            return;
        _stackRow[_stackCount] = candidate.MvRow;
        _stackCol[_stackCount] = candidate.MvCol;
        _stackWeight[_stackCount++] = weight;
    }

    /// <summary><c>has_top_right</c>.</summary>
    private bool HasTopRight(int bs)
    {
        var maskRow = _miRow & (_mibSize - 1);
        var maskCol = _miCol & (_mibSize - 1);
        if (bs > 16)
            return false;
        var hasTopRight = !((maskRow & bs) != 0 && (maskCol & bs) != 0);
        while (bs < _mibSize)
        {
            if ((maskCol & bs) == 0)
                break;
            if ((maskCol & (2 * bs)) != 0 && (maskRow & (2 * bs)) != 0)
            {
                hasTopRight = false;
                break;
            }

            bs <<= 1;
        }

        if (_bw < _bh && ((_miCol + _bw) & (_bh - 1)) != 0)
            hasTopRight = true;
        if (_bw > _bh && (_miRow & (_bw - 1)) != 0)
            hasTopRight = false;
        if (_mi.Partition == Av1Blocks.PartitionVertA && _bw == _bh && (maskRow & bs) != 0)
            hasTopRight = false;
        return hasTopRight;
    }
}
