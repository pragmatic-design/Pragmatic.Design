using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Jbig2;

/// <summary>
///     The pattern dictionary decoding procedure (T.88 6.7, segment 7.4.4): GRAYMAX + 1 patterns of one size, side by
///     side in one generic region, its first adaptive pixel one pattern to the left.
/// </summary>
internal static class PatternDictionaryDecoder
{
    // An adaptive pixel is a signed byte: a pattern wider than this would put the first one out of its reach.
    private const int WidestPattern = 128;

    public static Jbig2Bitmap[] Decode(ReadOnlyMemory<byte> segment, Jbig2Budget budget)
    {
        var data = segment.Span;
        if (data.Length < 7)
            throw new ImageDecodeException("JBIG2: a pattern dictionary segment is cut short.");
        var flags = data[0];
        var mmr = (flags & 1) != 0;
        var template = (flags >> 1) & 3;
        int width = data[1];
        int height = data[2];
        var count = BinaryPrimitives.ReadUInt32BigEndian(data[3..]) + 1L;
        if (width == 0 || height == 0)
            throw new ImageDecodeException($"JBIG2: a pattern dictionary of {width} x {height} pixel patterns.");
        if (width > WidestPattern && !mmr)
            throw new ImageDecodeException($"JBIG2: a pattern dictionary's patterns are {width} pixels wide, past the {WidestPattern} its adaptive pixel reaches.");

        var total = width * count;
        budget.CheckArea(total, height, "a pattern dictionary");
        budget.Spend(total * height);
        var coded = segment[7..];
        Jbig2Bitmap collective;
        if (mmr)
        {
            collective = GenericRegionDecoder.Mmr(coded, (int)total, height, budget);
        }
        else
        {
            sbyte[] adaptive = template == 0 ? [(sbyte)-width, 0, -3, -1, 2, -2, -2, -2] : [(sbyte)-width, 0];
            collective = GenericRegionDecoder.Arithmetic(coded, (int)total, height, template, false, adaptive, budget);
        }

        var patterns = new Jbig2Bitmap[count];
        for (var i = 0; i < count; i++)
            patterns[i] = collective.Area((long)i * width, 0, width, height);
        return patterns;
    }
}
