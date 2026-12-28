using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Jbig2;

/// <summary>
///     The header of a symbol dictionary segment (T.88 7.4.2.1): how its symbols are coded, how many it exports and
///     defines, and where its coded data starts. The Huffman table selectors are 0 to 3 as the flags give them.
/// </summary>
internal sealed record Jbig2SymbolDictionaryHeader(
    bool Huffman,
    bool RefineAggregate,
    int HeightTable,
    int WidthTable,
    int BitmapSizeTable,
    int AggregateCountTable,
    bool ContextUsed,
    bool ContextRetained,
    int Template,
    int RefinementTemplate,
    sbyte[] Adaptive,
    sbyte[] RefinementAdaptive,
    uint Exported,
    uint New,
    int DataOffset)
{
    public static Jbig2SymbolDictionaryHeader Read(ReadOnlySpan<byte> data)
    {
        if (data.Length < 2)
            throw new ImageDecodeException("JBIG2: a symbol dictionary segment is cut short in its flags.");
        var flags = BinaryPrimitives.ReadUInt16BigEndian(data);
        var huffman = (flags & 1) != 0;
        var refineAggregate = (flags & 2) != 0;
        var template = (flags >> 10) & 3;
        var refinementTemplate = (flags >> 12) & 1;
        var offset = 2;

        sbyte[] adaptive = [];
        if (!huffman)
        {
            adaptive = Signed(data, offset, template == 0 ? 8 : 2, "adaptive pixels");
            offset += adaptive.Length;
        }

        sbyte[] refinementAdaptive = [];
        if (refineAggregate && refinementTemplate == 0)
        {
            refinementAdaptive = Signed(data, offset, 4, "refinement adaptive pixels");
            offset += 4;
        }

        if (data.Length < offset + 8)
            throw new ImageDecodeException("JBIG2: a symbol dictionary segment is cut short in its symbol counts.");
        var header = new Jbig2SymbolDictionaryHeader(huffman, refineAggregate, (flags >> 2) & 3, (flags >> 4) & 3, (flags >> 6) & 1,
            (flags >> 7) & 1, (flags & 0x100) != 0, (flags & 0x200) != 0, template, refinementTemplate, adaptive, refinementAdaptive,
            BinaryPrimitives.ReadUInt32BigEndian(data[offset..]), BinaryPrimitives.ReadUInt32BigEndian(data[(offset + 4)..]), offset + 8);
        if (huffman && (header.HeightTable == 2 || header.WidthTable == 2))
            throw new ImageDecodeException("JBIG2: a symbol dictionary selects a Huffman table T.88 does not define.");
        return header;
    }

    private static sbyte[] Signed(ReadOnlySpan<byte> data, int offset, int count, string what)
    {
        if (data.Length < offset + count)
            throw new ImageDecodeException($"JBIG2: a symbol dictionary segment is cut short in its {what}.");
        var values = new sbyte[count];
        for (var i = 0; i < count; i++)
            values[i] = (sbyte)data[offset + i];
        return values;
    }
}
