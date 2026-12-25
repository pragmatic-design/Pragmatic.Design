using System.Buffers.Binary;
using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Reading;

/// <summary>
///     The cross-reference data of a file (ISO 32000-1 §7.5): classic tables and cross-reference
///     streams, followed back through <c>/Prev</c> and <c>/XRefStm</c>, the first trailer's keys
///     winning. When the chain cannot be read, or an object is not where it says, the file is scanned
///     for <c>n g obj</c> and the table rebuilt from what is actually there: readers repair, they do
///     not refuse.
/// </summary>
internal sealed class CrossReference
{
    private readonly Dictionary<int, XrefEntry> _entries = [];

    public PdfDictionary Trailer { get; } = new();

    /// <summary>Whether the table came from a scan of the file rather than from its cross-reference sections.</summary>
    public bool Rebuilt { get; private set; }

    /// <summary>The offset of the last cross-reference section, as <c>startxref</c> gave it; −1 after a rebuild.</summary>
    public long StartXref { get; private set; } = -1;

    /// <summary>Whether the last section was a cross-reference stream (an incremental update then writes one too).</summary>
    public bool UsesXrefStream { get; private set; }

    public bool TryGet(int number, out XrefEntry entry) => _entries.TryGetValue(number, out entry);

    public IEnumerable<KeyValuePair<int, XrefEntry>> Entries => _entries;

    public int HighestNumber => _entries.Count == 0 ? 0 : _entries.Keys.Max();

    public static CrossReference Read(PdfObjectParser parser)
    {
        var xref = new CrossReference();
        try
        {
            xref.ReadChain(parser);
            if (xref.Trailer["Root"] is null)
                throw new PdfReadException("The trailer names no catalog.");
        }
        catch (Exception e) when (e is PdfReadException or ArgumentOutOfRangeException or IndexOutOfRangeException or InvalidDataException)
        {
            xref.Rebuild(parser);
        }

        return xref;
    }

    private void ReadChain(PdfObjectParser parser)
    {
        var data = parser.Data.Span;
        var start = FindStartXref(data);
        if (start < 0)
            throw new PdfReadException("No startxref.");
        StartXref = start;

        var seen = new HashSet<long>();
        var queue = new Queue<long>();
        queue.Enqueue(start);
        var first = true;
        while (queue.Count > 0)
        {
            var offset = queue.Dequeue();
            if (offset < 0 || offset >= data.Length || !seen.Add(offset))
                continue;
            var trailer = ReadSection(parser, (int)offset, out var isStream);
            if (first)
            {
                UsesXrefStream = isStream;
                first = false;
            }

            // A hybrid file's /XRefStm comes before /Prev; both are followed.
            if (trailer["XRefStm"] is PdfNumber hybrid)
                queue.Enqueue((long)hybrid.Value);
            if (trailer["Prev"] is PdfNumber previous)
                queue.Enqueue((long)previous.Value);
            foreach (var (key, value) in trailer.Entries)
            {
                if (Trailer[key.Value] is null)
                    Trailer.Set(key.Value, value);
            }
        }
    }

    /// <summary>The number after the last <c>startxref</c> in the file's tail.</summary>
    private static long FindStartXref(ReadOnlySpan<byte> data)
    {
        var tail = data.Length > 2048 ? data[^2048..] : data;
        var index = tail.LastIndexOf("startxref"u8);
        if (index < 0)
            return -1;
        var lexer = new PdfLexer(tail, index + "startxref".Length);
        var token = lexer.Next();
        return token.Kind == PdfTokenKind.Number ? (long)lexer.NumberValue(token) : -1;
    }

    /// <summary>One section at an offset: a classic table with its trailer, or a cross-reference stream. Entries already known are kept (the newest section is read first).</summary>
    private PdfDictionary ReadSection(PdfObjectParser parser, int offset, out bool isStream)
    {
        var lexer = new PdfLexer(parser.Data.Span, offset);
        var token = lexer.Next();
        if (lexer.KeywordIs(token, "xref"u8))
        {
            isStream = false;
            return ReadTable(parser, ref lexer);
        }

        // A cross-reference stream: "n g obj <<…>> stream".
        isStream = true;
        var (_, value) = parser.ParseIndirect(offset);
        if (value is not PdfStream stream)
            throw new PdfReadException($"No cross-reference section at offset {offset}.");
        ReadStream(stream);
        return stream;
    }

    private PdfDictionary ReadTable(PdfObjectParser parser, ref PdfLexer lexer)
    {
        while (true)
        {
            var token = lexer.Next();
            if (lexer.KeywordIs(token, "trailer"u8))
            {
                var position = lexer.Position;
                var trailer = parser.Parse(ref position);
                return trailer as PdfDictionary ?? throw new PdfReadException("The trailer is not a dictionary.");
            }

            if (token.Kind != PdfTokenKind.Number)
                throw new PdfReadException($"Malformed cross-reference table at {lexer.Position}.");
            var first = (int)lexer.NumberValue(token);
            var countToken = lexer.Next();
            if (countToken.Kind != PdfTokenKind.Number)
                throw new PdfReadException($"Malformed cross-reference table at {lexer.Position}.");
            var count = (int)lexer.NumberValue(countToken);
            if (count < 0)
                throw new PdfReadException("Negative subsection count.");

            // Sized once, not doubled as it fills; an entry is 20 bytes, so a count the data cannot hold reserves no more than the data.
            _entries.EnsureCapacity(_entries.Count + Math.Min(count, (parser.Data.Length - lexer.Position) / 20 + 1));
            for (var i = 0; i < count; i++)
            {
                var offsetToken = lexer.Next();
                var generationToken = lexer.Next();
                var type = lexer.Next();
                if (offsetToken.Kind != PdfTokenKind.Number || generationToken.Kind != PdfTokenKind.Number || type.Kind != PdfTokenKind.Keyword)
                    throw new PdfReadException($"Malformed cross-reference entry at {lexer.Position}.");
                var number = first + i;
                if (_entries.ContainsKey(number))
                    continue;
                if (lexer.KeywordIs(type, "n"u8))
                    _entries[number] = XrefEntry.AtOffset((long)lexer.NumberValue(offsetToken), (int)lexer.NumberValue(generationToken));
                else
                    _entries[number] = new XrefEntry(XrefEntryKind.Free, 0, 0, 0, 0);
            }
        }
    }

    private void ReadStream(PdfStream stream)
    {
        var widths = stream["W"] as PdfArray ?? throw new PdfReadException("A cross-reference stream has no /W.");
        var w = new int[widths.Count];
        for (var i = 0; i < w.Length; i++)
            w[i] = widths[i] is PdfNumber n ? (int)n.Value : 0;
        if (w.Length < 3)
            throw new PdfReadException("A cross-reference stream's /W has fewer than three widths.");
        var size = stream["Size"] is PdfNumber s ? (int)s.Value : 0;
        var ranges = new List<(int First, int Count)>();
        if (stream["Index"] is PdfArray index)
        {
            for (var i = 0; i + 1 < index.Count; i += 2)
                ranges.Add(((int)((PdfNumber)index[i]).Value, (int)((PdfNumber)index[i + 1]).Value));
        }
        else
        {
            ranges.Add((0, size));
        }

        var data = stream.Decode().Span;
        var rowLength = w[0] + w[1] + w[2];
        if (rowLength > 0)
            _entries.EnsureCapacity(_entries.Count + data.Length / rowLength); // one row per entry: sized once, not doubled
        var position = 0;
        foreach (var (first, count) in ranges)
        {
            for (var i = 0; i < count && position + rowLength <= data.Length; i++, position += rowLength)
            {
                var type = w[0] == 0 ? 1 : (int)Field(data, position, w[0]);
                var second = Field(data, position + w[0], w[1]);
                var third = (int)Field(data, position + w[0] + w[1], w[2]);
                var number = first + i;
                if (_entries.ContainsKey(number))
                    continue;
                _entries[number] = type switch
                {
                    1 => XrefEntry.AtOffset(second, third),
                    2 => XrefEntry.InStream((int)second, third),
                    _ => new XrefEntry(XrefEntryKind.Free, 0, 0, 0, 0),
                };
            }
        }

        static long Field(ReadOnlySpan<byte> data, int at, int width)
        {
            long value = 0;
            for (var k = 0; k < width; k++)
                value = (value << 8) | data[at + k];
            return value;
        }
    }

    /// <summary>
    ///     Scans the whole file for <c>n g obj</c> and <c>trailer</c>, the last occurrence of an object
    ///     winning, and registers the objects inside every object stream met; the catalog is the trailer's
    ///     or, failing that, the object with <c>/Type /Catalog</c>.
    /// </summary>
    public void Rebuild(PdfObjectParser parser)
    {
        _entries.Clear();
        Rebuilt = true;
        StartXref = -1;
        var data = parser.Data.Span;
        var objectStreams = new List<int>();
        PdfDictionary? lastTrailer = null;
        var keep = new PdfDictionary();
        foreach (var (key, value) in Trailer.Entries)
            keep.Set(key.Value, value);

        var position = 0;
        while (position < data.Length)
        {
            var index = data[position..].IndexOf("obj"u8);
            if (index < 0)
                break;
            var at = position + index;
            position = at + 3;
            if (at + 3 < data.Length && PdfLexer.IsRegular(data[at + 3]))
                continue; // "object", "objstm"…
            // Backwards: whitespace, generation, whitespace, number.
            var i = at - 1;
            while (i >= 0 && PdfLexer.IsWhitespace(data[i]))
                i--;
            var generationEnd = i + 1;
            while (i >= 0 && data[i] is >= (byte)'0' and <= (byte)'9')
                i--;
            var generationStart = i + 1;
            if (generationStart == generationEnd || i < 0 || !PdfLexer.IsWhitespace(data[i]))
                continue;
            while (i >= 0 && PdfLexer.IsWhitespace(data[i]))
                i--;
            var numberEnd = i + 1;
            while (i >= 0 && data[i] is >= (byte)'0' and <= (byte)'9')
                i--;
            var numberStart = i + 1;
            if (numberStart == numberEnd || (i >= 0 && PdfLexer.IsRegular(data[i])))
                continue;

            var number = ParseInt(data[numberStart..numberEnd]);
            var generation = ParseInt(data[generationStart..generationEnd]);
            if (number < 0 || generation < 0)
                continue;
            _entries[number] = XrefEntry.AtOffset(numberStart, generation);

            // Peek at the object: an object stream, or a catalog to fall back on.
            var lexer = new PdfLexer(data, at + 3);
            var token = lexer.Next();
            if (token.Kind == PdfTokenKind.DictionaryOpen)
            {
                var slice = data.Slice(token.Start, Math.Min(400, data.Length - token.Start));
                if (slice.IndexOf("/ObjStm"u8) >= 0)
                    objectStreams.Add(number);
                else if (slice.IndexOf("/Catalog"u8) >= 0 && keep["Root"] is null)
                    keep.Set("Root", new PdfIndirect(new PdfReference(number, generation)));
            }
        }

        // Trailers: the last one with a /Root wins for the keys it has.
        position = 0;
        while (position < data.Length)
        {
            var index = data[position..].IndexOf("trailer"u8);
            if (index < 0)
                break;
            var at = position + index + "trailer".Length;
            position = at;
            try
            {
                var p = at;
                if (parser.Parse(ref p) is PdfDictionary trailer)
                    lastTrailer = trailer;
            }
            catch (PdfReadException)
            {
            }
        }

        // Cross-reference streams carry the trailer keys in their dictionaries.
        foreach (var (number, entry) in _entries.ToArray())
        {
            if (entry.Kind != XrefEntryKind.Offset)
                continue;
            var slice = data.Slice((int)entry.Offset, Math.Min(300, data.Length - (int)entry.Offset));
            if (slice.IndexOf("/XRef"u8) < 0)
                continue;
            try
            {
                var (_, value) = parser.ParseIndirect((int)entry.Offset);
                if (value is PdfDictionary dictionary && dictionary["Root"] is not null)
                    lastTrailer = dictionary;
            }
            catch (PdfReadException)
            {
            }
        }

        foreach (var (key, value) in Trailer.Entries.ToArray())
            Trailer.Remove(key.Value);
        if (lastTrailer is not null)
        {
            foreach (var (key, value) in lastTrailer.Entries)
            {
                if (key.Value is not ("Prev" or "XRefStm" or "Type" or "W" or "Index" or "Length" or "Filter" or "DecodeParms"))
                    Trailer.Set(key.Value, value);
            }
        }

        foreach (var (key, value) in keep.Entries)
        {
            if (Trailer[key.Value] is null)
                Trailer.Set(key.Value, value);
        }

        // Objects inside object streams, unless the same number is in the file directly.
        foreach (var streamNumber in objectStreams)
        {
            try
            {
                var (_, value) = parser.ParseIndirect((int)_entries[streamNumber].Offset);
                if (value is not PdfStream stream)
                    continue;
                foreach (var (number, index) in ObjectStreamDirectory(stream))
                {
                    if (!_entries.TryGetValue(number, out var existing) || existing.Kind != XrefEntryKind.Offset)
                        _entries[number] = XrefEntry.InStream(streamNumber, index);
                }
            }
            catch (PdfReadException)
            {
            }
        }

        if (Trailer["Root"] is null)
            throw new PdfReadException("No catalog found, even after scanning the file.");
    }

    /// <summary>The (object number, index) pairs an object stream's header lists.</summary>
    public static List<(int Number, int Index)> ObjectStreamDirectory(PdfStream stream)
    {
        var count = stream.IntegerOf("N", 0);
        var data = stream.Decode().Span;
        var lexer = new PdfLexer(data, 0);
        var pairs = new List<(int, int)>(count);
        for (var i = 0; i < count; i++)
        {
            var number = lexer.Next();
            var offset = lexer.Next();
            if (number.Kind != PdfTokenKind.Number || offset.Kind != PdfTokenKind.Number)
                break;
            pairs.Add(((int)lexer.NumberValue(number), i));
        }

        return pairs;
    }

    private static int ParseInt(ReadOnlySpan<byte> digits)
    {
        if (digits.Length == 0 || digits.Length > 10)
            return -1;
        long value = 0;
        foreach (var d in digits)
            value = value * 10 + (d - (byte)'0');
        return value > int.MaxValue ? -1 : (int)value;
    }
}
