using Pragmatic.Imaging.Codecs.Arithmetic;

namespace Pragmatic.Imaging.Codecs.Jbig2;

/// <summary>
///     The symbol dictionary decoding procedure (T.88 6.5.5): symbols in height classes, each coded as a generic region,
///     as a refinement or aggregate of symbols before it, or, with Huffman coding, as one collective bitmap per height
///     class; then the run lengths of the symbols it exports (6.5.10).
/// </summary>
internal sealed class SymbolDictionaryDecoder
{
    private readonly Jbig2SymbolDictionaryHeader _header;
    private readonly ReadOnlyMemory<byte> _data;
    private readonly Jbig2Budget _budget;
    private readonly List<Jbig2Bitmap> _symbols;
    private readonly int _inputCount;
    private readonly int _symbolCodeLength;

    // Arithmetic coding.
    private readonly MqDecoder? _coder;
    private readonly Jbig2IntegerDecoder _dh = new();
    private readonly Jbig2IntegerDecoder _dw = new();
    private readonly Jbig2IntegerDecoder _ex = new();
    private readonly Jbig2IntegerDecoder _ai = new();
    private readonly Jbig2IntegerDecoder _rdx = new();
    private readonly Jbig2IntegerDecoder _rdy = new();
    private readonly Jbig2SymbolIdDecoder? _id;
    private readonly byte[] _genericContexts;
    private readonly byte[] _refinementContexts;

    // Huffman coding.
    private readonly Jbig2BitReader? _reader;
    private readonly Jbig2HuffmanTable? _heightTable;
    private readonly Jbig2HuffmanTable? _widthTable;
    private readonly Jbig2HuffmanTable? _bitmapSizeTable;
    private readonly Jbig2HuffmanTable? _aggregateCountTable;
    private readonly Jbig2HuffmanTextValues? _huffmanValues;

    private IJbig2TextValues? _aggregateValues;

    private SymbolDictionaryDecoder(Jbig2SymbolDictionaryHeader header, ReadOnlyMemory<byte> data, IReadOnlyList<Jbig2Bitmap> input,
        Queue<Jbig2HuffmanTable> tables, Jbig2SymbolDictionary? contextsFrom, Jbig2Budget budget)
    {
        _header = header;
        _data = data;
        _budget = budget;
        _symbols = [.. input];
        _inputCount = input.Count;

        // 6.5.8.2.3: the bits that number every symbol the dictionary can refer to, at least one with Huffman coding.
        var total = (long)input.Count + header.New;
        var length = 0;
        while ((1L << length) < total)
            length++;
        _symbolCodeLength = header.Huffman ? Math.Max(1, length) : length;

        _genericContexts = contextsFrom?.GenericContexts is { } generic ? [.. generic] : new byte[GenericRegionDecoder.ContextCount(header.Template)];
        _refinementContexts = contextsFrom?.RefinementContexts is { } refinement
            ? [.. refinement]
            : new byte[RefinementRegionDecoder.ContextCount(header.RefinementTemplate)];

        if (header.Huffman)
        {
            _reader = new Jbig2BitReader(data);
            _heightTable = header.HeightTable == 3 ? Custom(tables, "heights") : Jbig2StandardTables.Get(header.HeightTable == 0 ? 4 : 5);
            _widthTable = header.WidthTable == 3 ? Custom(tables, "widths") : Jbig2StandardTables.Get(header.WidthTable == 0 ? 2 : 3);
            _bitmapSizeTable = header.BitmapSizeTable == 1 ? Custom(tables, "bitmap sizes") : Jbig2StandardTables.Get(1);
            _aggregateCountTable = header.AggregateCountTable == 1 ? Custom(tables, "aggregate counts") : Jbig2StandardTables.Get(1);
            _huffmanValues = new Jbig2HuffmanTextValues(_reader, data, Jbig2TextTables.ForAggregates(), null, _symbolCodeLength);
        }
        else
        {
            _coder = new MqDecoder(data);
            _id = new Jbig2SymbolIdDecoder(_symbolCodeLength);
        }
    }

    /// <summary>
    ///     Decodes a symbol dictionary segment: <paramref name="input" /> are the symbols of the dictionaries it refers to,
    ///     <paramref name="tables" /> its referred table segments in order, and <paramref name="last" /> the last dictionary
    ///     it refers to, whose contexts it starts from if it says so.
    /// </summary>
    public static Jbig2SymbolDictionary Decode(ReadOnlyMemory<byte> segment, IReadOnlyList<Jbig2Bitmap> input,
        IReadOnlyList<Jbig2HuffmanTable> tables, Jbig2SymbolDictionary? last, Jbig2Budget budget)
    {
        var header = Jbig2SymbolDictionaryHeader.Read(segment.Span);

        // 7.4.2.2: with Huffman coding and no refinement no bitmap is arithmetic coded, and there are no contexts.
        var arithmeticBitmaps = !header.Huffman || header.RefineAggregate;
        Jbig2SymbolDictionary? contextsFrom = null;
        if (header.ContextUsed && arithmeticBitmaps)
        {
            // 7.4.2.2 (3): the coding must be the one the contexts were retained with.
            if (last is not { GenericContexts: not null } || !SameCoding(last.Header, header))
                throw new ImageDecodeException("JBIG2: a symbol dictionary uses the contexts of one that did not retain them for its coding.");
            contextsFrom = last;
        }

        var decoder = new SymbolDictionaryDecoder(header, segment[header.DataOffset..], input, new Queue<Jbig2HuffmanTable>(tables),
            contextsFrom, budget);
        var exported = decoder.Run();
        var retain = header.ContextRetained && arithmeticBitmaps;
        return new Jbig2SymbolDictionary(exported, header, retain ? decoder._genericContexts : null,
            retain ? decoder._refinementContexts : null);
    }

    private List<Jbig2Bitmap> Run()
    {
        long height = 0;
        var decoded = 0L;
        while (decoded < _header.New)
        {
            // 6.5.6: a height class, its height a difference from the one before.
            height += Huffman ? _heightTable!.Decode(_reader!, "a height class's height") : _dh.Decode(_coder!, "a height class's height");
            if (height < 0 || height > int.MaxValue)
                throw new ImageDecodeException($"JBIG2: a symbol height class of {height} rows.");
            var first = _symbols.Count;
            List<int>? widths = Huffman && !_header.RefineAggregate ? [] : null;
            long width = 0;
            long total = 0;
            while (true)
            {
                // 6.5.7: each width a difference from the one before; out of band ends the class.
                int dw;
                var more = Huffman ? _widthTable!.TryDecode(_reader!, out dw) : _dw.TryDecode(_coder!, out dw);
                if (!more || decoded == _header.New)
                    break;
                width += dw;
                total += width;
                if (width < 0 || width > int.MaxValue || total > int.MaxValue)
                    throw new ImageDecodeException($"JBIG2: a symbol width of {width} pixels in a class of {total}.");
                _budget.CheckArea(width, height, "a symbol");
                _budget.Spend(Math.Max(1, width * height));
                if (widths is null)
                    _symbols.Add(Symbol((int)width, (int)height));
                else
                    widths.Add((int)width);
                decoded++;
            }

            if (widths is not null)
                CollectiveBitmap(widths, (int)total, (int)height);
            _budget.Row();
            if (_symbols.Count == first && widths is null && decoded < _header.New && height == 0 && total == 0)
                throw new ImageDecodeException("JBIG2: a symbol dictionary has an empty height class of no height.");
        }

        return Exported();
    }

    private bool Huffman => _header.Huffman;

    // 6.5.8: a symbol of a height class, from the generic region procedure or as a refinement or aggregate.
    private Jbig2Bitmap Symbol(int width, int height)
    {
        if (!_header.RefineAggregate)
        {
            return GenericRegionDecoder.Arithmetic(_coder!, _genericContexts, width, height, _header.Template, false, _header.Adaptive,
                _budget);
        }

        var count = Huffman
            ? _aggregateCountTable!.Decode(_reader!, "an aggregate's symbol count")
            : _ai.Decode(_coder!, "an aggregate's symbol count");
        if (count <= 0)
            throw new ImageDecodeException($"JBIG2: an aggregate symbol of {count} symbols.");
        return count > 1 ? Aggregate(width, height, count) : Refined(width, height);
    }

    // 6.5.8.2.1: an aggregate of several symbols is a text region of the dictionary's own symbols (Table 17).
    private Jbig2Bitmap Aggregate(int width, int height, int count)
    {
        _aggregateValues ??= Huffman ? _huffmanValues! : new Jbig2ArithmeticTextValues(_coder!, _id!, _rdx, _rdy);
        var region = new Jbig2TextRegion(width, height, count, 0, Jbig2ReferenceCorner.TopLeft, false, Jbig2Combination.Or, false, 0,
            true, _header.RefinementTemplate, _header.RefinementAdaptive);
        return TextRegionDecoder.Decode(region, _symbols, _aggregateValues, _refinementContexts, _budget);
    }

    // 6.5.8.2.2: one symbol refined, with no size change.
    private Jbig2Bitmap Refined(int width, int height)
    {
        int id, dx, dy;
        MqDecoder coder;
        if (Huffman)
        {
            id = (int)_reader!.ReadBits(_symbolCodeLength);
            dx = Jbig2StandardTables.Get(15).Decode(_reader, "a refinement's x offset");
            dy = Jbig2StandardTables.Get(15).Decode(_reader, "a refinement's y offset");
            coder = _huffmanValues!.Bitmap(Jbig2StandardTables.Get(1).Decode(_reader, "a refinement's size"));
        }
        else
        {
            id = _id!.Decode(_coder!);
            dx = _rdx.Decode(_coder!, "a refinement's x offset");
            dy = _rdy.Decode(_coder!, "a refinement's y offset");
            coder = _coder!;
        }

        if ((uint)id >= (uint)_symbols.Count)
            throw new ImageDecodeException($"JBIG2: a refined symbol refers to symbol {id} of {_symbols.Count}.");
        var refined = RefinementRegionDecoder.Decode(coder, _refinementContexts, width, height, _header.RefinementTemplate, false,
            _header.RefinementAdaptive, _symbols[id], dx, dy, _budget);
        if (Huffman)
            _huffmanValues!.EndRefinement();
        return refined;
    }

    // 6.5.9: the symbols of a Huffman-coded height class are one bitmap, side by side, uncompressed or MMR coded.
    private void CollectiveBitmap(List<int> widths, int total, int height)
    {
        var size = _bitmapSizeTable!.Decode(_reader!, "a collective bitmap's size");
        _reader!.Align();
        var start = _reader.BytePosition;
        var stride = (total + 7) / 8;
        var bytes = size == 0 ? (long)stride * height : size;
        if (bytes < 0 || bytes > _data.Length - start)
            throw new ImageDecodeException($"JBIG2: a collective bitmap of {bytes} bytes runs past the data.");

        Jbig2Bitmap collective;
        if (size == 0)
        {
            collective = new Jbig2Bitmap(total, height);
            for (var y = 0; y < height; y++)
                _data.Span.Slice(start + y * stride, stride).CopyTo(collective.Row(y));
        }
        else
        {
            collective = GenericRegionDecoder.Mmr(_data.Slice(start, size), total, height, _budget);
        }

        _reader.SkipBytes((int)bytes);
        var x = 0;
        foreach (var width in widths)
        {
            _symbols.Add(collective.Area(x, 0, width, height));
            x += width;
        }
    }

    // 6.5.10: runs of symbols, the input ones then the new ones, alternately not exported and exported.
    private List<Jbig2Bitmap> Exported()
    {
        var exported = new List<Jbig2Bitmap>();
        var index = 0;
        var exporting = false;
        var runs = 0L;
        while (index < _symbols.Count)
        {
            var run = Huffman ? Jbig2StandardTables.Get(1).Decode(_reader!, "an export run") : _ex.Decode(_coder!, "an export run");
            if (run < 0 || run > _symbols.Count - index)
                throw new ImageDecodeException($"JBIG2: an export run of {run} symbols with {_symbols.Count - index} left.");
            if (++runs > 2L * _symbols.Count + 2)
                throw new ImageDecodeException("JBIG2: a symbol dictionary's export runs do not reach its last symbol.");
            for (var i = 0; i < run; i++, index++)
            {
                if (exporting && exported.Count < _header.Exported)
                    exported.Add(_symbols[index]);
            }

            exporting = !exporting;
        }

        return exported;
    }

    private static bool SameCoding(Jbig2SymbolDictionaryHeader retained, Jbig2SymbolDictionaryHeader header) =>
        retained.Huffman == header.Huffman && retained.RefineAggregate == header.RefineAggregate && retained.Template == header.Template &&
        retained.RefinementTemplate == header.RefinementTemplate && retained.Adaptive.AsSpan().SequenceEqual(header.Adaptive) &&
        retained.RefinementAdaptive.AsSpan().SequenceEqual(header.RefinementAdaptive);

    private static Jbig2HuffmanTable Custom(Queue<Jbig2HuffmanTable> tables, string what) =>
        tables.TryDequeue(out var table)
            ? table
            : throw new ImageDecodeException($"JBIG2: a symbol dictionary's table of {what} is a table segment it does not refer to.");
}
