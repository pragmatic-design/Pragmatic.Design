using Pragmatic.Imaging.Codecs.Arithmetic;

namespace Pragmatic.Imaging.Codecs.Jbig2;

/// <summary>
///     A text region's values from Huffman tables (T.88 6.4.6 to 6.4.11). A symbol identifier is read with the region's
///     symbol code table, or, in a symbol dictionary's aggregate, as a number of <c>SBSYMCODELEN</c> bits. A refined
///     symbol's bitmap is arithmetic coded in the bytes its size gives, with a decoder started on them (6.4.11 (5)).
/// </summary>
internal sealed class Jbig2HuffmanTextValues(Jbig2BitReader reader, ReadOnlyMemory<byte> data, Jbig2TextTables tables,
    Jbig2HuffmanTable? symbolCodes, int symbolCodeLength) : IJbig2TextValues
{
    private int _refinementBytes;

    public int DeltaT() => tables.Dt.Decode(reader, "a strip's T");

    public int FirstS() => tables.Fs.Decode(reader, "a strip's first S");

    public bool TryDeltaS(out int value) => tables.Ds.TryDecode(reader, out value);

    public int CurrentT(int logStrips) => (int)reader.ReadBits(logStrips);

    public int SymbolId() =>
        symbolCodes is null ? (int)reader.ReadBits(symbolCodeLength) : symbolCodes.Decode(reader, "a symbol identifier");

    public bool Refined() => reader.ReadBit() != 0;

    public (int Dw, int Dh, int Dx, int Dy, MqDecoder Coder) Refinement()
    {
        var dw = tables.Rdw.Decode(reader, "a refinement's width");
        var dh = tables.Rdh.Decode(reader, "a refinement's height");
        var dx = tables.Rdx.Decode(reader, "a refinement's x offset");
        var dy = tables.Rdy.Decode(reader, "a refinement's y offset");
        var coder = Bitmap(tables.Rsize.Decode(reader, "a refinement's size"));
        return (dw, dh, dx, dy, coder);
    }

    public void EndRefinement() => reader.SkipBytes(_refinementBytes);

    /// <summary>
    ///     The decoder of an arithmetic-coded bitmap of <paramref name="size" /> bytes at the next byte boundary, which
    ///     <see cref="EndRefinement" /> then moves past.
    /// </summary>
    public MqDecoder Bitmap(int size)
    {
        reader.Align();
        var start = reader.BytePosition;
        if (size < 0 || size > data.Length - start)
            throw new ImageDecodeException($"JBIG2: a refined symbol's bitmap of {size} bytes runs past the data.");
        _refinementBytes = size;
        return new MqDecoder(data.Slice(start, size));
    }
}
