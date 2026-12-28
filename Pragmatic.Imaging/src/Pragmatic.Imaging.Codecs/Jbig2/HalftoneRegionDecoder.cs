using System.Buffers.Binary;
using Pragmatic.Imaging.Codecs.Arithmetic;
using Pragmatic.Imaging.Codecs.Ccitt;

namespace Pragmatic.Imaging.Codecs.Jbig2;

/// <summary>
///     The halftone region decoding procedure (T.88 6.6, segment 7.4.5): a grid of cells, each the pattern its value in
///     a gray-scale image names, the gray-scale image coded as Gray-coded bitplanes (Annex C.5).
/// </summary>
internal static class HalftoneRegionDecoder
{
    private const int EndOfBlock = 0x001001;

    public static Jbig2Bitmap Decode(ReadOnlyMemory<byte> segment, IReadOnlyList<Jbig2Bitmap> patterns, Jbig2Budget budget)
    {
        var data = segment.Span;
        var info = Jbig2RegionInfo.Read(data);
        var offset = Jbig2RegionInfo.Length;
        if (data.Length < offset + 21)
            throw new ImageDecodeException("JBIG2: a halftone region segment is cut short in its grid.");
        var flags = data[offset];
        var mmr = (flags & 1) != 0;
        var template = (flags >> 1) & 3;
        var enableSkip = (flags & 8) != 0;
        var combination = (flags >> 4) & 7;
        if (combination > (int)Jbig2Combination.Replace)
            throw new ImageDecodeException($"JBIG2: {combination} is not a combination operator.");
        var gridWidth = BinaryPrimitives.ReadUInt32BigEndian(data[(offset + 1)..]);
        var gridHeight = BinaryPrimitives.ReadUInt32BigEndian(data[(offset + 5)..]);
        long gridX = BinaryPrimitives.ReadInt32BigEndian(data[(offset + 9)..]);
        long gridY = BinaryPrimitives.ReadInt32BigEndian(data[(offset + 13)..]);
        long stepX = BinaryPrimitives.ReadUInt16BigEndian(data[(offset + 17)..]);
        long stepY = BinaryPrimitives.ReadUInt16BigEndian(data[(offset + 19)..]);
        offset += 21;

        if (patterns.Count == 0)
            throw new ImageDecodeException("JBIG2: a halftone region refers to a pattern dictionary of no patterns.");
        budget.CheckArea(info.Width, info.Height, "a region");
        budget.Spend((long)info.Width * info.Height);
        budget.CheckArea(gridWidth, gridHeight, "a halftone grid");
        var pattern = patterns[0];
        var bitmap = new Jbig2Bitmap((int)info.Width, (int)info.Height, (flags & 0x80) != 0);

        // 6.6.5.1: a cell whose pattern falls wholly outside the region is not coded.
        Jbig2Bitmap? skip = null;
        if (enableSkip)
        {
            skip = new Jbig2Bitmap((int)gridWidth, (int)gridHeight);
            for (var m = 0; m < gridHeight; m++)
            {
                for (var n = 0; n < gridWidth; n++)
                {
                    var (x, y) = Cell(gridX, gridY, stepX, stepY, m, n);
                    if (x + pattern.Width <= 0 || x >= bitmap.Width || y + pattern.Height <= 0 || y >= bitmap.Height)
                        skip.SetBlack(n, m);
                }
            }
        }

        // 6.6.5 (3): the bitplanes that number every pattern.
        var planes = 0;
        while ((1L << planes) < patterns.Count)
            planes++;
        budget.Spend((long)gridWidth * gridHeight * Math.Max(1, planes));
        var gray = GrayScale(segment[offset..], (int)gridWidth, (int)gridHeight, planes, mmr, template, skip, budget);

        // 6.6.5.2: each cell's pattern, combined at its place on the grid.
        budget.Spend((long)gridWidth * gridHeight * pattern.Width * pattern.Height);
        for (var m = 0; m < gridHeight; m++)
        {
            for (var n = 0; n < gridWidth; n++)
            {
                var value = gray[m * (int)gridWidth + n];
                if (value >= patterns.Count)
                    throw new ImageDecodeException($"JBIG2: a halftone cell names pattern {value} of {patterns.Count}.");
                var (x, y) = Cell(gridX, gridY, stepX, stepY, m, n);
                bitmap.Compose(patterns[value], x, y, (Jbig2Combination)combination);
            }

            budget.Row();
        }

        return bitmap;
    }

    private static (long X, long Y) Cell(long gridX, long gridY, long stepX, long stepY, long m, long n) =>
        ((gridX + m * stepY + n * stepX) >> 8, (gridY + m * stepX - n * stepY) >> 8);

    // C.5: the most significant plane first, each next one XORed with the one decoded before it (Gray code).
    private static int[] GrayScale(ReadOnlyMemory<byte> data, int width, int height, int planes, bool mmr, int template, Jbig2Bitmap? skip,
        Jbig2Budget budget)
    {
        var values = new int[width * height];
        if (planes == 0)
            return values;

        sbyte[] adaptive = [(sbyte)(template <= 1 ? 3 : 2), -1, -3, -1, 2, -2, -2, -2];
        var coder = mmr ? null : new MqDecoder(data);
        var contexts = mmr ? null : new byte[GenericRegionDecoder.ContextCount(template)];
        var consumed = 0;
        Jbig2Bitmap? above = null;
        for (var j = planes - 1; j >= 0; j--)
        {
            var plane = mmr
                ? MmrPlane(data, ref consumed, width, height, budget)
                : GenericRegionDecoder.Arithmetic(coder!, contexts!, width, height, template, false, adaptive, budget, skip);
            if (above is not null)
                plane.Compose(above, 0, 0, Jbig2Combination.Xor);
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                    values[y * width + x] |= plane.Get(x, y) << j;
            }

            above = plane;
        }

        return values;
    }

    // An MMR-coded bitplane ends in an end of block, which the next one starts after, at a byte boundary.
    private static Jbig2Bitmap MmrPlane(ReadOnlyMemory<byte> data, ref int consumed, int width, int height, Jbig2Budget budget)
    {
        var plane = new Jbig2Bitmap(width, height);
        if (width == 0 || consumed >= data.Length)
            return plane;
        var rest = data[consumed..];
        var decoder = new CcittDecoder(rest, width);
        for (var y = 0; y < height; y++)
        {
            if (!decoder.ReadLine(plane.Row(y)))
                break;
            budget.Row();
        }

        var bits = decoder.BitPosition;
        if (Peek24(rest.Span, bits) == EndOfBlock)
            bits += 24;
        consumed += (int)Math.Min(rest.Length, (bits + 7) / 8);
        return plane;
    }

    private static int Peek24(ReadOnlySpan<byte> data, long bit)
    {
        var value = 0;
        for (var i = 0; i < 24; i++, bit++)
        {
            var index = bit >> 3;
            var b = index < data.Length ? (data[(int)index] >> (7 - (int)(bit & 7))) & 1 : 0;
            value = (value << 1) | b;
        }

        return value;
    }
}
