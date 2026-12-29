namespace Pragmatic.Imaging.Codecs.Jbig2;

/// <summary>The Huffman tables a Huffman-coded text region reads its values with (T.88 7.4.3.1.6, or Table 17 in a symbol dictionary).</summary>
internal sealed record Jbig2TextTables(
    Jbig2HuffmanTable Fs,
    Jbig2HuffmanTable Ds,
    Jbig2HuffmanTable Dt,
    Jbig2HuffmanTable Rdw,
    Jbig2HuffmanTable Rdh,
    Jbig2HuffmanTable Rdx,
    Jbig2HuffmanTable Rdy,
    Jbig2HuffmanTable Rsize)
{
    /// <summary>The tables of a symbol dictionary's aggregate symbols (T.88 Table 17): B.6, B.8, B.11, B.15 four times, B.1.</summary>
    public static Jbig2TextTables ForAggregates() =>
        new(Jbig2StandardTables.Get(6), Jbig2StandardTables.Get(8), Jbig2StandardTables.Get(11), Jbig2StandardTables.Get(15),
            Jbig2StandardTables.Get(15), Jbig2StandardTables.Get(15), Jbig2StandardTables.Get(15), Jbig2StandardTables.Get(1));
}
