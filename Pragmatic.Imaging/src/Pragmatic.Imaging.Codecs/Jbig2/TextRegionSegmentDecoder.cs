using System.Buffers.Binary;
using Pragmatic.Imaging.Codecs.Arithmetic;

namespace Pragmatic.Imaging.Codecs.Jbig2;

/// <summary>
///     Reads a text region segment (T.88 7.4.3): its flags, its Huffman table selection or refinement adaptive pixels,
///     its instance count, and, with Huffman coding, the symbol code table its data starts with (7.4.3.1.7); then decodes
///     the region from the symbols of the dictionaries it refers to.
/// </summary>
internal static class TextRegionSegmentDecoder
{
    private const int RunCodes = 35;

    public static Jbig2Bitmap Decode(ReadOnlyMemory<byte> segment, IReadOnlyList<Jbig2Bitmap> symbols, IReadOnlyList<Jbig2HuffmanTable> tables,
        Jbig2Budget budget)
    {
        var data = segment.Span;
        var info = Jbig2RegionInfo.Read(data);
        var offset = Jbig2RegionInfo.Length;
        if (data.Length < offset + 2)
            throw new ImageDecodeException("JBIG2: a text region segment is cut short in its flags.");
        var flags = BinaryPrimitives.ReadUInt16BigEndian(data[offset..]);
        offset += 2;
        var huffman = (flags & 1) != 0;
        var refine = (flags & 2) != 0;
        var refinementTemplate = (flags >> 15) & 1;

        // A signed five-bit number.
        var dsOffset = (flags >> 10) & 0x1F;
        if (dsOffset > 0x0F)
            dsOffset -= 0x20;

        var huffmanFlags = 0;
        if (huffman)
        {
            if (data.Length < offset + 2)
                throw new ImageDecodeException("JBIG2: a text region segment is cut short in its Huffman flags.");
            huffmanFlags = BinaryPrimitives.ReadUInt16BigEndian(data[offset..]);
            offset += 2;
        }

        sbyte[] adaptive = [];
        if (refine && refinementTemplate == 0)
        {
            if (data.Length < offset + 4)
                throw new ImageDecodeException("JBIG2: a text region segment is cut short in its refinement adaptive pixels.");
            adaptive = [(sbyte)data[offset], (sbyte)data[offset + 1], (sbyte)data[offset + 2], (sbyte)data[offset + 3]];
            offset += 4;
        }

        if (data.Length < offset + 4)
            throw new ImageDecodeException("JBIG2: a text region segment is cut short in its instance count.");
        var instances = BinaryPrimitives.ReadUInt32BigEndian(data[offset..]);
        offset += 4;

        budget.CheckArea(info.Width, info.Height, "a region");
        budget.Spend((long)info.Width * info.Height);
        var region = new Jbig2TextRegion((int)info.Width, (int)info.Height, instances, (flags >> 2) & 3, (Jbig2ReferenceCorner)((flags >> 4) & 3),
            (flags & 0x40) != 0, (Jbig2Combination)((flags >> 7) & 3), (flags & 0x200) != 0, dsOffset, refine, refinementTemplate, adaptive);

        var coded = segment[offset..];
        IJbig2TextValues values;
        if (huffman)
        {
            var selected = Tables(huffmanFlags, new Queue<Jbig2HuffmanTable>(tables));
            var reader = new Jbig2BitReader(coded);
            var codes = SymbolCodes(reader, symbols.Count);
            values = new Jbig2HuffmanTextValues(reader, coded, selected, codes, 0);
        }
        else
        {
            var length = 0;
            while ((1L << length) < symbols.Count)
                length++;
            values = new Jbig2ArithmeticTextValues(new MqDecoder(coded), new Jbig2SymbolIdDecoder(length));
        }

        return TextRegionDecoder.Decode(region, symbols, values, new byte[RefinementRegionDecoder.ContextCount(refinementTemplate)], budget);
    }

    // 7.4.3.1.6: each table a standard one, or the next table segment the region refers to.
    private static Jbig2TextTables Tables(int flags, Queue<Jbig2HuffmanTable> custom)
    {
        return new Jbig2TextTables(
            Select(flags & 3, [6, 7], custom, "first S"),
            Select((flags >> 2) & 3, [8, 9, 10], custom, "S"),
            Select((flags >> 4) & 3, [11, 12, 13], custom, "T"),
            Select((flags >> 6) & 3, [14, 15], custom, "refinement width"),
            Select((flags >> 8) & 3, [14, 15], custom, "refinement height"),
            Select((flags >> 10) & 3, [14, 15], custom, "refinement x offset"),
            Select((flags >> 12) & 3, [14, 15], custom, "refinement y offset"),
            Select((flags >> 14) & 1, [1], custom, "refinement size", 1));
    }

    private static Jbig2HuffmanTable Select(int selector, int[] standard, Queue<Jbig2HuffmanTable> custom, string what, int customSelector = 3)
    {
        if (selector == customSelector)
        {
            return custom.TryDequeue(out var table)
                ? table
                : throw new ImageDecodeException($"JBIG2: a text region's table of {what} values is a table segment it does not refer to.");
        }

        return selector < standard.Length
            ? Jbig2StandardTables.Get(standard[selector])
            : throw new ImageDecodeException($"JBIG2: a text region selects a table of {what} values T.88 does not define.");
    }

    // 7.4.3.1.7: the lengths of 35 run codes, then the code length of each symbol in those run codes, to a byte boundary.
    private static Jbig2HuffmanTable SymbolCodes(Jbig2BitReader reader, int symbols)
    {
        var runLines = new Jbig2HuffmanLine[RunCodes];
        for (var i = 0; i < RunCodes; i++)
            runLines[i] = new Jbig2HuffmanLine((int)reader.ReadBits(4), 0, i);
        var runs = new Jbig2HuffmanTable(runLines);

        var lengths = new int[symbols];
        var index = 0;
        while (index < symbols)
        {
            var code = runs.Decode(reader, "a symbol code length");
            int length, count;
            switch (code)
            {
                case < 32:
                    (length, count) = (code, 1);
                    break;
                case 32:
                    if (index == 0)
                        throw new ImageDecodeException("JBIG2: a text region's symbol code lengths repeat a length before the first.");
                    (length, count) = (lengths[index - 1], (int)reader.ReadBits(2) + 3);
                    break;
                case 33:
                    (length, count) = (0, (int)reader.ReadBits(3) + 3);
                    break;
                default:
                    (length, count) = (0, (int)reader.ReadBits(7) + 11);
                    break;
            }

            if (count > symbols - index)
                throw new ImageDecodeException($"JBIG2: a text region's symbol code lengths run {count - (symbols - index)} past its symbols.");
            for (var i = 0; i < count; i++)
                lengths[index++] = length;
        }

        if (reader.Overrun)
            throw new ImageDecodeException("JBIG2: a text region segment is cut short in its symbol code table.");
        reader.Align();
        var lines = new Jbig2HuffmanLine[symbols];
        for (var i = 0; i < symbols; i++)
            lines[i] = new Jbig2HuffmanLine(lengths[i], 0, i);
        return new Jbig2HuffmanTable(lines);
    }
}
