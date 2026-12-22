// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     One transform block's coefficients, <c>read_coeffs_txb</c>: the end of block, the levels in reverse scan order
///     with contexts from the levels already read, then the signs and the Golomb remainders in forward order.
/// </summary>
internal sealed partial class Av1TileDecoder
{
    private const int PadHorizontal = 4;

    /// <summary><c>fimode_to_intradir</c>: the intra mode a filter intra mode stands for.</summary>
    private static ReadOnlySpan<byte> FilterIntraToMode => [0, 1, 2, 6, 0];

    private static ReadOnlySpan<short> EobGroupStart => [0, 1, 2, 3, 5, 9, 17, 33, 65, 129, 257, 513];
    private static ReadOnlySpan<byte> EobOffsetBits => [0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9];

    private readonly byte[] _levels = new byte[(32 + PadHorizontal) * (32 + PadHorizontal) + 16];
    private readonly int[] _signedLevels = new int[32 * 32];
    private readonly int[] _scanIndices = new int[32 * 32];

    /// <summary>Returns the context the block leaves for its neighbours: the clipped level sum and the DC sign.</summary>
    private int ReadCoeffsTxb(int plane, int blkRow, int blkCol, int txSize, int skipContext, int dcSignContext, out int txType)
    {
        _eob = 0;
        var txsContext = Av1TxSizes.EntropyContext(txSize);
        var planeType = plane == 0 ? 0 : 1;
        if (_reader.Flag(_cdf.TxbSkip(txsContext, skipContext)))
        {
            if (plane == 0)
                _txTypeMap[TxTypeIndex(blkRow, blkCol)] = Av1TxTypes.DctDct;
            txType = Av1TxTypes.DctDct;
            _observer.TransformBlock(plane, blkRow, blkCol, txSize, -1, 0, [], []);
            return 0;
        }

        if (plane == 0)
            ReadTxType(blkRow, blkCol, txSize);
        txType = TxType(plane, blkRow, blkCol, txSize);
        var txClass = Av1TxTypes.Class[txType];
        var scan = Av1Scans.Of(txSize, txType);
        var coded = Av1TxSizes.Adjusted(txSize);
        var bhl = (int)Av1TxSizes.HighLog2[coded];
        var width = (int)Av1TxSizes.Wide[coded];

        var log2Minus4 = Av1TxSizes.Log2Minus4[txSize];
        var eobPt = _reader.Symbol(_cdf.EobPt(log2Minus4, planeType, txClass == Av1TxTypes.ClassTwoD ? 0 : 1), log2Minus4 + 5) + 1;
        var offsetBits = EobOffsetBits[eobPt];
        var eobExtra = 0;
        if (offsetBits > 0)
        {
            if (_reader.Flag(_cdf.EobExtra(txsContext, planeType, eobPt - 3)))
                eobExtra += 1 << (offsetBits - 1);
            eobExtra += _reader.Literal(offsetBits - 1);
        }

        var eob = EobGroupStart[eobPt] + (eobPt > 2 ? eobExtra : 0);
        var levels = _levels.AsSpan();
        levels[..((Av1TxSizes.High[coded] + PadHorizontal) * (width + PadHorizontal) + 16)].Clear();

        var last = eob - 1;
        var lastPos = (int)scan[last];
        var lastContext = last == 0 ? 0 : last <= (width << bhl) / 8 ? 1 : last <= (width << bhl) / 4 ? 2 : 3;
        var level = _reader.Symbol(_cdf.CoeffBaseEob(txsContext, planeType, lastContext), 3) + 1;
        if (level > 2)
            level += ReadBaseRange(Math.Min(txsContext, Av1TxSizes.Tx32X32), planeType, BrContextEob(lastPos, bhl, txClass));
        levels[PaddedIndex(lastPos, bhl)] = (byte)level;

        if (eob > 1)
        {
            var offsets = Av1Scans.ContextOffset(txSize);
            var end = txClass == Av1TxTypes.ClassTwoD ? 1 : 0;
            for (var c = eob - 2; c >= end; c--)
                ReadLevel(scan[c], txsContext, planeType, bhl, txClass, offsets, true);
            if (txClass == Av1TxTypes.ClassTwoD)
                ReadLevel(scan[0], txsContext, planeType, bhl, txClass, offsets, false);
        }

        var reconstructing = _picture is not null;
        var (dcStep, acStep, matrixLevel) = reconstructing ? Quantizer(plane) : default;
        var matrix = reconstructing ? Av1Dequantizer.Matrix(matrixLevel, plane, txSize, txType) : [];
        if (reconstructing)
        {
            _eob = eob;
            _dequantizedCount = width * Av1TxSizes.High[coded];
        }

        var count = 0;
        var culLevel = 0;
        var dc = 0;
        for (var c = 0; c < eob; c++)
        {
            var pos = scan[c];
            var magnitude = (int)levels[PaddedIndex(pos, bhl)];
            if (magnitude == 0)
                continue;
            var negative = c == 0
                ? _reader.Flag(_cdf.DcSign(planeType, dcSignContext))
                : _reader.Bit() != 0;
            if (magnitude >= 15)
                magnitude += ReadGolomb();
            if (c == 0)
                dc = negative ? -magnitude : magnitude;
            if (reconstructing)
                _dequantized[pos] = Av1Dequantizer.Coefficient(magnitude, negative, pos, dcStep, acStep, matrix, txSize);
            _scanIndices[count] = c;
            _signedLevels[count++] = negative ? -magnitude : magnitude;
            culLevel += magnitude & 0xfffff;
        }

        _observer.TransformBlock(plane, blkRow, blkCol, txSize, txType, eob, _scanIndices.AsSpan(0, count), _signedLevels.AsSpan(0, count));
        culLevel = Math.Min(7, culLevel);
        if (dc < 0)
            culLevel |= 8;
        else if (dc > 0)
            culLevel += 16;
        return culLevel;
    }

    /// <summary>One level of <c>read_coeffs_reverse</c> or, for the two-dimensional class, <c>read_coeffs_reverse_2d</c>.</summary>
    private void ReadLevel(int pos, int txsContext, int planeType, int bhl, int txClass, ReadOnlySpan<byte> offsets, bool twoDimensionalFast)
    {
        var levels = _levels.AsSpan();
        var padded = PaddedIndex(pos, bhl);
        var stride = (1 << bhl) + PadHorizontal;
        int context;
        if (txClass == Av1TxTypes.ClassTwoD && twoDimensionalFast)
        {
            var mag = Math.Min((int)levels[padded + stride], 3) + Math.Min((int)levels[padded + 1], 3)
                + Math.Min((int)levels[padded + stride + 1], 3) + Math.Min((int)levels[padded + 2 * stride], 3)
                + Math.Min((int)levels[padded + 2], 3);
            context = Math.Min((mag + 1) >> 1, 4) + offsets[pos];
        }
        else
        {
            context = LowerLevelsContext(levels, padded, stride, pos, bhl, txClass, offsets);
        }

        var level = _reader.Symbol(_cdf.CoeffBase(txsContext, planeType, context), 4);
        if (level > 2)
        {
            var brContext = txClass == Av1TxTypes.ClassTwoD && twoDimensionalFast
                ? BrContext2D(levels, pos, bhl)
                : BrContext(levels, pos, bhl, txClass);
            level += ReadBaseRange(Math.Min(txsContext, Av1TxSizes.Tx32X32), planeType, brContext);
        }

        levels[padded] = (byte)level;
    }

    /// <summary><c>get_lower_levels_ctx</c>: <c>get_nz_mag</c> then <c>get_nz_map_ctx_from_stats</c>.</summary>
    private static int LowerLevelsContext(
        ReadOnlySpan<byte> levels, int padded, int stride, int pos, int bhl, int txClass, ReadOnlySpan<byte> offsets)
    {
        var mag = Math.Min((int)levels[padded + stride], 3) + Math.Min((int)levels[padded + 1], 3);
        if (txClass == Av1TxTypes.ClassTwoD)
            mag += Math.Min((int)levels[padded + stride + 1], 3) + Math.Min((int)levels[padded + 2 * stride], 3)
                + Math.Min((int)levels[padded + 2], 3);
        else if (txClass == Av1TxTypes.ClassVertical)
            mag += Math.Min((int)levels[padded + 2], 3) + Math.Min((int)levels[padded + 3], 3)
                + Math.Min((int)levels[padded + 4], 3);
        else
            mag += Math.Min((int)levels[padded + 2 * stride], 3) + Math.Min((int)levels[padded + 3 * stride], 3)
                + Math.Min((int)levels[padded + 4 * stride], 3);

        if ((txClass | pos) == 0)
            return 0;
        var context = Math.Min((mag + 1) >> 1, 4);
        var col = pos >> bhl;
        var row = pos - (col << bhl);
        return txClass switch
        {
            Av1TxTypes.ClassTwoD => context + offsets[pos],
            Av1TxTypes.ClassHorizontal => context + NzOneDimensional(col),
            _ => context + NzOneDimensional(row),
        };
    }

    /// <summary><c>nz_map_ctx_offset_1d</c>.</summary>
    private static int NzOneDimensional(int index) => 26 + (index == 0 ? 0 : index == 1 ? 5 : 10);

    /// <summary><c>get_br_ctx_eob</c>.</summary>
    private static int BrContextEob(int pos, int bhl, int txClass)
    {
        if (pos == 0)
            return 0;
        var col = pos >> bhl;
        var row = pos - (col << bhl);
        var near = txClass switch
        {
            Av1TxTypes.ClassTwoD => row < 2 && col < 2,
            Av1TxTypes.ClassHorizontal => col == 0,
            _ => row == 0,
        };
        return near ? 7 : 14;
    }

    /// <summary><c>get_br_ctx_2d</c>.</summary>
    private static int BrContext2D(ReadOnlySpan<byte> levels, int pos, int bhl)
    {
        var col = pos >> bhl;
        var row = pos - (col << bhl);
        var stride = (1 << bhl) + PadHorizontal;
        var at = col * stride + row;
        var mag = Math.Min((int)levels[at + 1], 15) + Math.Min((int)levels[at + stride], 15)
            + Math.Min((int)levels[at + 1 + stride], 15);
        mag = Math.Min((mag + 1) >> 1, 6);
        return (row | col) < 2 ? mag + 7 : mag + 14;
    }

    /// <summary><c>get_br_ctx</c>.</summary>
    private static int BrContext(ReadOnlySpan<byte> levels, int pos, int bhl, int txClass)
    {
        var col = pos >> bhl;
        var row = pos - (col << bhl);
        var stride = (1 << bhl) + PadHorizontal;
        var at = col * stride + row;
        var mag = levels[at + 1] + levels[at + stride];
        bool near;
        switch (txClass)
        {
            case Av1TxTypes.ClassTwoD:
                mag += levels[at + stride + 1];
                near = row < 2 && col < 2;
                break;
            case Av1TxTypes.ClassHorizontal:
                mag += levels[at + (stride << 1)];
                near = col == 0;
                break;
            default:
                mag += levels[at + 2];
                near = row == 0;
                break;
        }

        mag = Math.Min((mag + 1) >> 1, 6);
        if (pos == 0)
            return mag;
        return near ? mag + 7 : mag + 14;
    }

    /// <summary>Up to four base range symbols of three each, stopping at the first below three.</summary>
    private int ReadBaseRange(int txsContext, int planeType, int context)
    {
        var cdf = _cdf.CoeffBr(txsContext, planeType, context);
        var total = 0;
        for (var i = 0; i < 12; i += 3)
        {
            var k = _reader.Symbol(cdf, 4);
            total += k;
            if (k < 3)
                break;
        }

        return total;
    }

    /// <summary><c>read_golomb</c>.</summary>
    private int ReadGolomb()
    {
        var length = 0;
        var bit = 0;
        while (bit == 0)
        {
            bit = _reader.Bit();
            if (++length > 20)
                throw new ImageDecodeException("An AV1 coefficient has an invalid Golomb length.");
        }

        var x = 1;
        for (var i = 0; i < length - 1; i++)
            x = (x << 1) + _reader.Bit();
        return x - 1;
    }

    private static int PaddedIndex(int index, int bhl) => index + ((index >> bhl) << 2);

    private int TxTypeIndex(int blkRow, int blkCol) => (_miRow + blkRow) * _txTypeStride + _miCol + blkCol;

    /// <summary><c>av1_read_tx_type</c>.</summary>
    private void ReadTxType(int blkRow, int blkCol, int txSize)
    {
        var index = TxTypeIndex(blkRow, blkCol);
        _txTypeMap[index] = Av1TxTypes.DctDct;
        if (_mi.Skip || _frame.SegmentFeatureActive(_mi.SegmentId, Av1FrameHeader.SegmentLevelSkip)
            || _frame.SegmentQIndex[_mi.SegmentId] == 0)
            return;
        var inter = _mi.UseIntrabc;
        var setType = Av1TxTypes.SetType(txSize, inter, _frame.ReducedTxSet);
        var symbols = Av1TxTypes.SetSize[setType];
        if (symbols <= 1)
            return;
        var set = Av1TxTypes.CdfSet(setType, inter);
        var square = Av1TxSizes.Square[txSize];
        var mode = _mi.UseFilterIntra ? FilterIntraToMode[_mi.FilterIntraMode] : _mi.Mode;
        var symbol = inter
            ? _reader.Symbol(_cdf.InterExtTx(set, square), symbols)
            : _reader.Symbol(_cdf.IntraExtTx(set, square, mode), symbols);
        _txTypeMap[index] = (byte)Av1TxTypes.FromSymbol(setType, symbol);
    }

    /// <summary><c>av1_get_tx_type</c>.</summary>
    private int TxType(int plane, int blkRow, int blkCol, int txSize)
    {
        if (Lossless || Av1TxSizes.SquareUp[txSize] > Av1TxSizes.Tx32X32)
            return Av1TxTypes.DctDct;
        if (plane == 0)
            return _txTypeMap[TxTypeIndex(blkRow, blkCol)];
        var txType = _mi.UseIntrabc
            ? _txTypeMap[TxTypeIndex(blkRow << _ssy, blkCol << _ssx)]
            : Av1TxTypes.FromIntraMode[_mi.UvAsYMode];
        var setType = Av1TxTypes.SetType(txSize, _mi.UseIntrabc, _frame.ReducedTxSet);
        return Av1TxTypes.IsUsed(setType, txType) ? txType : Av1TxTypes.DctDct;
    }
}
