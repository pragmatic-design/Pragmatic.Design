// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     The coefficient scans of <c>scan.c</c> and the context offsets of <c>av1_nz_map_ctx_offset</c>, computed from
///     the rules that generate libaom's tables instead of copied. A position is <c>column * height + row</c> in the
///     transform as coded: a 64-point dimension codes its first 32.
/// </summary>
internal static class Av1Scans
{
    private const int Sizes = 19;

    private static readonly short[][] Diagonal = new short[Sizes][];
    private static readonly short[][] Rows = new short[Sizes][];
    private static readonly short[][] Columns = new short[Sizes][];
    private static readonly byte[][] Offsets = new byte[Sizes][];

    static Av1Scans()
    {
        for (var txSize = 0; txSize < Sizes; txSize++)
        {
            var coded = Av1TxSizes.Adjusted(txSize);
            int w = Av1TxSizes.Wide[coded], h = Av1TxSizes.High[coded];
            Diagonal[txSize] = DiagonalScan(w, h);
            Rows[txSize] = RowScan(w, h);
            Columns[txSize] = ColumnScan(w, h);
            Offsets[txSize] = ContextOffsets(Av1TxSizes.Wide[txSize], Av1TxSizes.High[txSize], w * h, h);
        }
    }

    /// <summary><c>get_scan</c>: vertical one-dimensional types scan by rows, horizontal ones by columns.</summary>
    public static ReadOnlySpan<short> Of(int txSize, int txType) => Av1TxTypes.Class[txType] switch
    {
        Av1TxTypes.ClassVertical => Rows[txSize],
        Av1TxTypes.ClassHorizontal => Columns[txSize],
        _ => Diagonal[txSize],
    };

    /// <summary><c>av1_nz_map_ctx_offset[tx_size]</c>, by position.</summary>
    public static ReadOnlySpan<byte> ContextOffset(int txSize) => Offsets[txSize];

    /// <summary>
    ///     Anti-diagonals from the top-left corner. A square transform alternates direction, starting upward from the
    ///     bottom-left on the second diagonal; a tall one walks each diagonal top to bottom, a wide one bottom to top.
    /// </summary>
    private static short[] DiagonalScan(int w, int h)
    {
        var scan = new short[w * h];
        var n = 0;
        for (var d = 0; d < w + h - 1; d++)
        {
            var first = Math.Max(0, d - w + 1);
            var last = Math.Min(h - 1, d);
            var downward = w == h ? d % 2 != 0 : w < h;
            for (var i = 0; i <= last - first; i++)
            {
                var row = downward ? first + i : last - i;
                scan[n++] = (short)((d - row) * h + row);
            }
        }

        return scan;
    }

    private static short[] RowScan(int w, int h)
    {
        var scan = new short[w * h];
        var n = 0;
        for (var row = 0; row < h; row++)
        for (var col = 0; col < w; col++)
            scan[n++] = (short)(col * h + row);
        return scan;
    }

    private static short[] ColumnScan(int w, int h)
    {
        var scan = new short[w * h];
        for (var i = 0; i < scan.Length; i++)
            scan[i] = (short)i;
        return scan;
    }

    /// <summary>The rule <c>get_nz_map_ctx_from_stats</c> documents for <c>av1_nz_map_ctx_offset</c>.</summary>
    private static byte[] ContextOffsets(int w, int h, int count, int codedHeight)
    {
        var offsets = new byte[count];
        for (var i = 1; i < count; i++)
        {
            int col = i / codedHeight, row = i % codedHeight;
            offsets[i] = w < h && row < 2 ? (byte)11
                : w > h && col < 2 ? (byte)16
                : row + col < 2 ? (byte)1
                : row + col < 4 ? (byte)6
                : (byte)21;
        }

        return offsets;
    }
}
