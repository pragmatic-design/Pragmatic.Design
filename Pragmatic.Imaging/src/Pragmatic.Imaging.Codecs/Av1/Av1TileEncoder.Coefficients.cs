// Follows rav1e (BSD-2-Clause, Copyright (c) 2017-2023 the rav1e contributors): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1;

internal sealed partial class Av1TileEncoder
{
    // Each context cell: the clamped sum of a transform block's level magnitudes in the low six bits, its DC sign above
    // them (1 negative, 2 positive), per 4×4 column (above) and row (left) of each plane.
    private const int LevelMask = 63;

    // k_eob_group_start and k_eob_offset_bits, by eob_pt.
    private static readonly ushort[] EobGroupStart = [0, 1, 2, 3, 5, 9, 17, 33, 65, 129, 257, 513];

    private static ReadOnlySpan<byte> EobOffsetBits => [0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9];

    private readonly byte[][] _aboveContext = new byte[3][];
    private readonly byte[][] _leftContext = new byte[3][];

    /// <summary>The position in scan order one past the last non-zero level: what the bitstream calls the eob.</summary>
    private static int EndOfBlock(ReadOnlySpan<int> levels, int n)
    {
        var scan = Av1Scans.For(n);
        for (var c = (n * n) - 1; c >= 0; c--)
        {
            if (levels[scan[c]] != 0)
                return c + 1;
        }

        return 0;
    }

    /// <summary>
    ///     coeffs() for the <paramref name="n" />-square transform block of <paramref name="plane" /> at 4×4 column
    ///     <paramref name="x4" /> and row <paramref name="y4" /> of that plane: all_zero, then for luma the transform type
    ///     where the size has a choice, the end of block, the levels from the last back to the first, then the signs and
    ///     the Golomb remainders from the first on. Reads the neighbours' contexts and leaves them as they were; returns the
    ///     cell <see cref="SetLevelContext" /> records for this block.
    /// </summary>
    private byte Coefficients<TSink>(
        ref TSink sink, int plane, int x4, int y4, int n, ReadOnlySpan<int> levels, int yMode, int txType, bool wholeBlock)
        where TSink : IAv1SymbolSink
    {
        var units = n >> 2;
        var txSize = System.Numerics.BitOperations.Log2((uint)n) - 2;
        var planeType = plane == 0 ? 0 : 1;
        var above = AboveContext(plane, x4, units);
        var left = LeftContext(plane, y4, units);
        var eob = EndOfBlock(levels, n);

        // all_zero: a luma transform as large as its block reads context 0, a smaller one the levels around it; chroma,
        // whose transform is always its block's, counts the neighbours with any level.
        var skipContext = plane > 0 ? 7 + (Any(above) ? 1 : 0) + (Any(left) ? 1 : 0)
            : wholeBlock ? 0
            : LumaSkipContext(above, left);
        sink.Symbol(eob == 0 ? 1 : 0, _cdfs.TxbSkip(txSize, skipContext));
        if (eob == 0)
            return 0;

        // A 32×32 transform has only DCT_DCT (TX_SET_DCTONLY), and chroma takes its type from UV_DC_PRED.
        if (plane == 0 && n < 32)
            sink.Symbol(txType, _cdfs.IntraTx(txSize, yMode));

        WriteEndOfBlock(ref sink, eob, n, txSize, planeType);
        var scan = Av1Scans.For(n);
        WriteLevels(ref sink, levels, scan, eob, n, txSize, planeType);
        var dcSignContext = DcSignContext(above, left);
        var sum = 0;
        for (var c = 0; c < eob; c++)
        {
            var value = levels[scan[c]];
            if (value == 0)
                continue;
            var magnitude = Math.Abs(value);
            sum += magnitude;
            if (c == 0)
                sink.Symbol(value < 0 ? 1 : 0, _cdfs.DcSign(planeType, dcSignContext));
            else
                sink.Bit(value < 0 ? 1 : 0);
            if (magnitude > 14)
                sink.Golomb((uint)(magnitude - 15));
        }

        var dc = levels[0];
        return (byte)(Math.Min(sum, LevelMask) | (dc < 0 ? 1 << 6 : dc > 0 ? 2 << 6 : 0));
    }

    /// <summary>Records <paramref name="cell" /> for the transform block's columns above and rows to the left.</summary>
    private void SetLevelContext(int plane, int x4, int y4, int n, byte cell)
    {
        AboveContext(plane, x4, n >> 2).Fill(cell);
        LeftContext(plane, y4, n >> 2).Fill(cell);
    }

    // The cells of the plane's 4×4 columns from x4, counted from the tile's first column.
    private Span<byte> AboveContext(int plane, int x4, int count) =>
        _aboveContext[plane].AsSpan(x4 - (plane == 0 ? _colStart : _colStart >> 1), count);

    // The cells of the plane's 4×4 rows from y4, counted from the superblock's first row: 16 of them in luma, 8 in chroma.
    private Span<byte> LeftContext(int plane, int y4, int count) =>
        _leftContext[plane].AsSpan(y4 & (plane == 0 ? 15 : 7), count);

    private void WriteEndOfBlock<TSink>(ref TSink sink, int eob, int n, int txSize, int planeType)
        where TSink : IAv1SymbolSink
    {
        var eobPt = 1;
        while (eobPt < EobGroupStart.Length - 1 && eob >= EobGroupStart[eobPt + 1])
            eobPt++;
        var extra = eob - EobGroupStart[eobPt];
        sink.Symbol(eobPt - 1, _cdfs.EobPt(n, planeType));
        var bits = EobOffsetBits[eobPt];
        if (bits == 0)
            return;
        sink.Symbol((extra >> (bits - 1)) & 1, _cdfs.EobExtra(txSize, planeType, eobPt - 3));
        for (var i = bits - 2; i >= 0; i--)
            sink.Bit((extra >> i) & 1);
    }

    private void WriteLevels<TSink>(
        ref TSink sink, ReadOnlySpan<int> levels, ReadOnlySpan<ushort> scan, int eob, int n, int txSize, int planeType)
        where TSink : IAv1SymbolSink
    {
        var area = n * n;
        for (var c = eob - 1; c >= 0; c--)
        {
            int position = scan[c];
            var magnitude = Math.Abs(levels[position]);
            if (c == eob - 1)
            {
                var eobContext = c == 0 ? 0 : c <= area / 8 ? 1 : c <= area / 4 ? 2 : 3;
                sink.Symbol(Math.Min(magnitude, 3) - 1, _cdfs.CoeffBaseEob(txSize, planeType, eobContext));
            }
            else
            {
                sink.Symbol(Math.Min(magnitude, 3), _cdfs.CoeffBase(txSize, planeType, BaseContext(levels, position, n)));
            }

            if (magnitude <= 2)
                continue;
            var range = magnitude - 3;
            var brContext = RangeContext(levels, position, n);
            for (var idx = 0; idx < 12; idx += 3)
            {
                var k = Math.Min(range - idx, 3);
                sink.Symbol(k, _cdfs.CoeffBr(txSize, planeType, brContext));
                if (k < 3)
                    break;
            }
        }
    }

    // get_nz_map_ctx for the two-dimensional class: the clamped magnitudes of the five neighbours that follow the
    // position, its frequency row and column given by the horizontal-first layout. The offsets are those of
    // av1_nz_map_ctx_offset, the same for every square size.
    private static int BaseContext(ReadOnlySpan<int> levels, int position, int n)
    {
        if (position == 0)
            return 0;
        var h = position / n;
        var v = position % n;
        var mag = Clamped(levels, h, v + 1, n, 3) + Clamped(levels, h + 1, v, n, 3) + Clamped(levels, h + 1, v + 1, n, 3)
            + Clamped(levels, h, v + 2, n, 3) + Clamped(levels, h + 2, v, n, 3);
        var context = Math.Min((mag + 1) >> 1, 4);
        var distance = h + v;
        return context + (distance < 2 ? 1 : distance < 4 ? 6 : 21);
    }

    // get_br_ctx for the two-dimensional class.
    private static int RangeContext(ReadOnlySpan<int> levels, int position, int n)
    {
        var h = position / n;
        var v = position % n;
        var mag = Clamped(levels, h, v + 1, n, 127) + Clamped(levels, h + 1, v, n, 127) + Clamped(levels, h + 1, v + 1, n, 127);
        mag = Math.Min((mag + 1) >> 1, 6);
        if (position == 0)
            return mag;
        return h < 2 && v < 2 ? mag + 7 : mag + 14;
    }

    private static int Clamped(ReadOnlySpan<int> levels, int h, int v, int n, int max) =>
        h < n && v < n ? Math.Min(Math.Abs(levels[(h * n) + v]), max) : 0;

    private static int DcSignContext(ReadOnlySpan<byte> above, ReadOnlySpan<byte> left)
    {
        var sign = 0;
        foreach (var cell in above)
            sign += SignOf(cell);
        foreach (var cell in left)
            sign += SignOf(cell);
        return sign < 0 ? 1 : sign > 0 ? 2 : 0;
    }

    private static int SignOf(byte cell) => (cell >> 6) switch { 1 => -1, 2 => 1, _ => 0 };

    // all_zero's context for a luma transform smaller than its block: the levels above and to the left, each the OR of
    // its cells' magnitudes capped at 4, through rav1e's skip_contexts[min][max], where max is the OR of both.
    private static int LumaSkipContext(ReadOnlySpan<byte> above, ReadOnlySpan<byte> left)
    {
        var top = 0;
        foreach (var cell in above)
            top |= cell;
        var side = 0;
        foreach (var cell in left)
            side |= cell;
        top &= LevelMask;
        side &= LevelMask;
        var max = Math.Min(top | side, 4);
        var min = Math.Min(Math.Min(top, side), 4);
        return min == 0 ? max == 0 ? 1 : max == 4 ? 3 : 2
            : max == 4 && min == 4 ? 6
            : max == 4 ? 5
            : 4;
    }

    private static bool Any(ReadOnlySpan<byte> cells)
    {
        foreach (var cell in cells)
        {
            if (cell != 0)
                return true;
        }

        return false;
    }
}
