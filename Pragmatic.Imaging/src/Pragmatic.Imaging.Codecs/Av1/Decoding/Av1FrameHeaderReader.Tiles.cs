// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>The tile info of the frame header: libaom's <c>read_tile_info</c> and <c>tile_common.c</c>.</summary>
internal static partial class Av1FrameHeaderReader
{
    private const int MaxTileWidth = 4096;
    private const int MaxTileArea = 4096 * 2304;
    private const int MaxTileColsOrRows = 64;

    private static void ReadTileInfo(ref Av1HeaderBits bits, Av1SequenceHeader sequence, Av1FrameHeader frame)
    {
        var miLog2 = sequence.SuperblockSize == 128 ? 5 : 4;
        var sbCols = CeilShift(frame.MiCols, miLog2);
        var sbRows = CeilShift(frame.MiRows, miLog2);
        var sbSizeLog2 = miLog2 + 2;
        var maxWidthSb = MaxTileWidth >> sbSizeLog2;
        var maxTileAreaSb = MaxTileArea >> (2 * sbSizeLog2);
        var minLog2Cols = TileLog2(maxWidthSb, sbCols);
        var maxLog2Cols = TileLog2(1, Math.Min(sbCols, MaxTileColsOrRows));
        var maxLog2Rows = TileLog2(1, Math.Min(sbRows, MaxTileColsOrRows));
        var minLog2 = Math.Max(TileLog2(maxTileAreaSb, sbCols * sbRows), minLog2Cols);

        frame.UniformTileSpacing = bits.Flag();
        int minInnerWidth;
        if (frame.UniformTileSpacing)
        {
            var log2Cols = minLog2Cols;
            while (log2Cols < maxLog2Cols && bits.Flag())
                log2Cols++;
            frame.TileColsLog2 = log2Cols;
            frame.TileCols = UniformStarts(frame.TileColStarts, sbCols, log2Cols);
            var tileWidth = Math.Min(CeilShift(sbCols, log2Cols) << miLog2, frame.MiCols);
            minInnerWidth = frame.TileCols > 1 ? tileWidth : -1;

            var log2Rows = Math.Max(minLog2 - log2Cols, 0);
            while (log2Rows < maxLog2Rows && bits.Flag())
                log2Rows++;
            frame.TileRowsLog2 = log2Rows;
            frame.TileRows = UniformStarts(frame.TileRowStarts, sbRows, log2Rows);
        }
        else
        {
            frame.TileCols = ExplicitStarts(ref bits, frame.TileColStarts, sbCols, maxWidthSb);
            frame.TileColsLog2 = TileLog2(1, frame.TileCols);
            var widest = 1;
            var narrowestInner = 65536;
            for (var i = 0; i < frame.TileCols; i++)
            {
                var size = frame.TileColStarts[i + 1] - frame.TileColStarts[i];
                widest = Math.Max(widest, size);
                if (i < frame.TileCols - 1)
                    narrowestInner = Math.Min(narrowestInner, size);
            }

            var areaSb = sbRows * sbCols;
            if (minLog2 != 0)
                areaSb >>= minLog2 + 1;
            var maxHeightSb = Math.Max(areaSb / widest, 1);
            minInnerWidth = frame.TileCols > 1 ? narrowestInner << miLog2 : -1;
            frame.TileRows = ExplicitStarts(ref bits, frame.TileRowStarts, sbRows, maxHeightSb);
            frame.TileRowsLog2 = TileLog2(1, frame.TileRows);
        }

        if (frame.TileCols > 1 && minInnerWidth << 2 < 64 << (frame.SuperresScaled ? 1 : 0))
            throw new ImageDecodeException("An AV1 tile column is narrower than the minimum tile width.");

        if (frame.TileCols * frame.TileRows > 1)
        {
            frame.ContextUpdateTileId = bits.Literal(frame.TileRowsLog2 + frame.TileColsLog2);
            if (frame.ContextUpdateTileId >= frame.TileCols * frame.TileRows)
                throw new ImageDecodeException("The AV1 context update tile does not exist.");
            frame.TileSizeBytes = bits.Literal(2) + 1;
        }
    }

    private static int UniformStarts(int[] starts, int sbCount, int log2)
    {
        var size = CeilShift(sbCount, log2);
        var count = 0;
        for (var start = 0; start < sbCount; start += size)
            starts[count++] = start;
        starts[count] = sbCount;
        return count;
    }

    private static int ExplicitStarts(ref Av1HeaderBits bits, int[] starts, int sbCount, int maxSizeSb)
    {
        var count = 0;
        var start = 0;
        var left = sbCount;
        for (; left > 0 && count < MaxTileColsOrRows; count++)
        {
            var size = 1 + bits.NonSymmetric(Math.Min(left, maxSizeSb));
            starts[count] = start;
            start += size;
            left -= size;
        }

        starts[count] = start + left;
        return count;
    }

    /// <summary>The smallest <c>k</c> with <c>block &lt;&lt; k &gt;= target</c>.</summary>
    private static int TileLog2(int block, int target)
    {
        var k = 0;
        while (block << k < target)
            k++;
        return k;
    }

    private static int CeilShift(int value, int shift) => (value + (1 << shift) - 1) >> shift;
}
