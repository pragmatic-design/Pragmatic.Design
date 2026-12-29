namespace Pragmatic.Imaging.Codecs.Jbig2;

/// <summary>
///     A line of a Huffman table (T.88 B.2): a prefix of <paramref name="PrefixLength" /> bits (0: the line is absent),
///     then <paramref name="RangeLength" /> bits added to <paramref name="RangeLow" />. A lower range line subtracts its 32
///     bits from <paramref name="RangeLow" />, an upper one adds them, and the out-of-band line has no value.
/// </summary>
internal readonly record struct Jbig2HuffmanLine(int PrefixLength, int RangeLength, int RangeLow, Jbig2HuffmanLineKind Kind = Jbig2HuffmanLineKind.Normal)
{
    public static Jbig2HuffmanLine Lower(int prefixLength, int rangeLow) => new(prefixLength, 32, rangeLow, Jbig2HuffmanLineKind.Lower);

    public static Jbig2HuffmanLine Upper(int prefixLength, int rangeLow) => new(prefixLength, 32, rangeLow, Jbig2HuffmanLineKind.Upper);

    public static Jbig2HuffmanLine OutOfBand(int prefixLength) => new(prefixLength, 0, 0, Jbig2HuffmanLineKind.OutOfBand);
}
