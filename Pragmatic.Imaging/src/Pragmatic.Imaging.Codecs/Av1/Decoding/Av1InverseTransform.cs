// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
using System.Runtime.CompilerServices;

namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     libaom's inverse transforms, <c>av1_highbd_inv_txfm_add_c</c> and the Walsh-Hadamard transform of lossless blocks:
///     a transform block's dequantized coefficients become the residual added to its prediction. Coefficients are in
///     libaom's layout, column by column, with at most 32 rows and columns (a 64-point transform codes only its first
///     32); the residual is the block row by row, the value libaom adds to each sample before it clips.
/// </summary>
internal static partial class Av1InverseTransform
{
    private const int Dct = 0;
    private const int Adst = 1;
    private const int FlipAdst = 2;
    private const int NewSqrt2 = 5793;
    private const int NewInvSqrt2 = 2896;
    private const int UnitQuantShift = 2;

    /// <summary><c>vtx_tab</c>: the one-dimensional transform of each type's columns.</summary>
    private static ReadOnlySpan<byte> ColumnType => [0, 1, 0, 1, 2, 0, 2, 1, 2, 3, 0, 3, 1, 3, 2, 3];

    /// <summary><c>htx_tab</c>: the one-dimensional transform of each type's rows.</summary>
    private static ReadOnlySpan<byte> RowType => [0, 0, 1, 1, 0, 2, 2, 2, 1, 3, 3, 0, 3, 1, 3, 2];

    /// <summary>The first of <c>av1_inv_txfm_shift_ls</c>'s pair, negated: the rounding after the rows. The columns round by 4.</summary>
    private static ReadOnlySpan<byte> RowShift => [0, 1, 2, 2, 2, 0, 0, 1, 1, 1, 1, 1, 1, 1, 1, 2, 2, 2, 2];

    /// <summary>
    ///     <c>inv_txfm2d_add_c</c>: the rows, each scaled by 1/sqrt(2) when the block is twice as wide as high or the other
    ///     way round, then the columns, with the clamps and the stage ranges libaom gives each bit depth.
    /// </summary>
    [SkipLocalsInit]
    public static void Inverse(ReadOnlySpan<int> coefficients, int txSize, int txType, int bitDepth, Span<int> residual)
    {
        int wide = Av1TxSizes.Wide[txSize];
        int high = Av1TxSizes.High[txSize];
        var codedRows = Math.Min(high, 32);
        var codedCols = Math.Min(wide, 32);
        var ratio = Av1TxSizes.WideLog2[txSize] - Av1TxSizes.HighLog2[txSize];
        var rowRange = bitDepth == 8 ? 16 : bitDepth == 10 ? 18 : 20;
        var colRange = bitDepth == 12 ? 18 : 16;
        var rowType = RowType[txType];
        var colType = ColumnType[txType];
        var rowShift = RowShift[txSize];

        Span<int> buffer = stackalloc int[wide * high];
        Span<int> line = stackalloc int[64];
        var row = line[..wide];
        var lastRow = -1;
        for (var r = 0; r < high; r++)
        {
            // Every one-dimensional transform maps zeros to zeros, rounding included: a row with no coefficient is skipped.
            var coded = CodedColumns(coefficients, r, codedRows, codedCols);
            if (coded == 0)
            {
                buffer.Slice(r * wide, wide).Clear();
                continue;
            }

            lastRow = r;
            if (coded == 1 && rowType == Dct)
            {
                // A DCT of its first input alone is that input's DC term on every output.
                var dc = coefficients[r];
                if (ratio is 1 or -1)
                    dc = RoundShift((long)dc * NewInvSqrt2, 12);
                var value = DcOnly(Clamp(dc, bitDepth + 8), rowRange);
                if (rowShift != 0)
                    value = RoundShift(value, rowShift);
                buffer.Slice(r * wide, wide).Fill(value);
                continue;
            }

            for (var c = 0; c < wide; c++)
            {
                var value = r < codedRows && c < codedCols ? coefficients[c * codedRows + r] : 0;
                if (ratio is 1 or -1)
                    value = RoundShift((long)value * NewInvSqrt2, 12);
                row[c] = Clamp(value, bitDepth + 8);
            }

            Transform(rowType, row, rowRange);
            if (rowShift != 0)
                for (var c = 0; c < wide; c++)
                    row[c] = RoundShift(row[c], rowShift);
            row.CopyTo(buffer[(r * wide)..]);
        }

        var column = line[..high];
        var columnClamp = Math.Max(bitDepth + 6, 16);
        if (lastRow <= 0 && colType == Dct)
        {
            // Only the first row is not zero: every column is a DCT of its first input alone, constant down the column.
            for (var c = 0; c < wide; c++)
            {
                var source = rowType == FlipAdst ? wide - 1 - c : c;
                var value = lastRow < 0 ? 0 : RoundShift(DcOnly(Clamp(buffer[source], columnClamp), colRange), 4);
                for (var r = 0; r < high; r++)
                    residual[r * wide + c] = value;
            }

            return;
        }

        for (var c = 0; c < wide; c++)
        {
            var source = rowType == FlipAdst ? wide - 1 - c : c;
            for (var r = 0; r < high; r++)
                column[r] = Clamp(buffer[r * wide + source], columnClamp);
            Transform(colType, column, colRange);
            for (var r = 0; r < high; r++)
                residual[r * wide + c] = RoundShift(column[colType == FlipAdst ? high - 1 - r : r], 4);
        }
    }

    /// <summary>One past the last column of <paramref name="row" /> with a coefficient; 0 when the row has none.</summary>
    private static int CodedColumns(ReadOnlySpan<int> coefficients, int row, int codedRows, int codedCols)
    {
        if (row >= codedRows)
            return 0;
        for (var c = codedCols - 1; c >= 0; c--)
        {
            if (coefficients[c * codedRows + row] != 0)
                return c + 1;
        }

        return 0;
    }

    /// <summary>
    ///     Every output of <see cref="InverseDct" /> when only its first input, <paramref name="dc" />, is not zero: the
    ///     butterflies of the odd half see zeros, and the even half reduces to the 2-point DCT, clamped at each stage.
    /// </summary>
    private static int DcOnly(int dc, int range) => Clamp(Btf(NewInvSqrt2, dc, NewInvSqrt2, 0), range);

    /// <summary>
    ///     <c>av1_highbd_iwht4x4_16_add_c</c>: the reversible transform of lossless blocks, whose coefficients are the residual
    ///     scaled by 4. libaom takes <c>av1_highbd_iwht4x4_1_add_c</c> when only the first coefficient is coded, a shortcut
    ///     whose result is this one's for every value of that coefficient, so it has no counterpart here.
    /// </summary>
    public static void InverseWalshHadamard(ReadOnlySpan<int> coefficients, Span<int> residual)
    {
        Span<int> output = stackalloc int[16];

        for (var i = 0; i < 4; i++)
        {
            var a1 = coefficients[i] >> UnitQuantShift;
            var c1 = coefficients[4 + i] >> UnitQuantShift;
            var d1 = coefficients[8 + i] >> UnitQuantShift;
            var b1 = coefficients[12 + i] >> UnitQuantShift;
            WalshHadamard(ref a1, ref b1, ref c1, ref d1);
            output[i] = a1;
            output[4 + i] = b1;
            output[8 + i] = c1;
            output[12 + i] = d1;
        }

        for (var i = 0; i < 4; i++)
        {
            var a1 = output[i * 4];
            var c1 = output[i * 4 + 1];
            var d1 = output[i * 4 + 2];
            var b1 = output[i * 4 + 3];
            WalshHadamard(ref a1, ref b1, ref c1, ref d1);
            residual[i] = a1;
            residual[4 + i] = b1;
            residual[8 + i] = c1;
            residual[12 + i] = d1;
        }
    }

    private static void WalshHadamard(ref int a1, ref int b1, ref int c1, ref int d1)
    {
        a1 += c1;
        d1 -= b1;
        var e1 = (a1 - d1) >> 1;
        b1 = e1 - b1;
        c1 = e1 - c1;
        a1 -= b1;
        d1 += c1;
    }

    /// <summary>One row or column in place; a flipped ADST is the ADST, the flip being the caller's.</summary>
    private static void Transform(int type, Span<int> data, int range)
    {
        switch (type)
        {
            case Dct:
                InverseDct(data, range);
                break;
            case Adst or FlipAdst:
                InverseAdst(data, range);
                break;
            default:
                InverseIdentity(data);
                break;
        }
    }

    /// <summary><c>round_shift</c>.</summary>
    private static int RoundShift(long value, int bits) => (int)((value + (1L << (bits - 1))) >> bits);

    /// <summary><c>clamp_value</c>: to a signed range of <paramref name="bits" />.</summary>
    private static int Clamp(int value, int bits) =>
        (int)Math.Clamp(value, -(1L << (bits - 1)), (1L << (bits - 1)) - 1);

    /// <summary>
    ///     <c>half_btf</c> at libaom's 12-bit cosines: each product in 32 bits, as libaom computes them, their sum in 64.
    /// </summary>
    private static int Btf(int w0, int in0, int w1, int in1) =>
        (int)(((long)(w0 * in0) + (long)(w1 * in1) + (1L << 11)) >> 12);
}
