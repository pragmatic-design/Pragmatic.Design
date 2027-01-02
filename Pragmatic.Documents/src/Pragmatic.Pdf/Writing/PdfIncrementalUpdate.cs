using System.Buffers;
using System.Buffers.Text;
using System.Diagnostics.CodeAnalysis;
using System.IO.Compression;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Writing;

/// <summary>
///     An update appended to an existing file (ISO 32000-1 §7.5.6): the original bytes untouched,
///     then the objects that changed or are new, then a cross-reference section of the kind the file
///     already ends with (table or stream) and a trailer whose <c>/Prev</c> points at the previous
///     one. This is what signing, filling forms and stamping do to a file: everything before the
///     update stays byte for byte, which a signature over it requires.
/// </summary>
internal sealed class PdfIncrementalUpdate : IPdfObjectWriter
{
    private readonly PdfDocumentReader _source;
    private readonly SortedDictionary<int, (PdfObject Value, PdfCompression Compression)> _objects = [];
    private int _next;

    public PdfIncrementalUpdate(PdfDocumentReader source)
        : this(source, toRewrite: false)
    {
    }

    /// <param name="source">The file the update follows.</param>
    /// <param name="toRewrite">
    ///     True for an update that is read back once and rewritten, never handed out: one may then follow a file whose
    ///     cross-reference data was rebuilt. It names no previous section, so reading it back scans the file again, and the
    ///     scan takes the last definition of each object, which is the update's.
    /// </param>
    public PdfIncrementalUpdate(PdfDocumentReader source, bool toRewrite)
    {
        if (source.WasRepaired && !toRewrite)
            throw new PdfReadException("The file's cross-reference data had to be rebuilt; an update cannot chain to it. Rewrite the file instead.");
        _source = source;
        _next = source.HighestObjectNumber + 1;
        Trailer = new PdfDictionary();
    }

    /// <summary>Entries for the new trailer beyond /Size, /Root, /Prev and /ID: /Info when it changes.</summary>
    public PdfDictionary Trailer { get; }

    public PdfReference Allocate() => new(_next++);

    /// <summary>Writes <paramref name="value" /> under <paramref name="reference" />: a replacement for an existing object, or a new one from <see cref="Allocate" />.</summary>
    public void Set(PdfReference reference, PdfObject value, PdfCompression compression = PdfCompression.Flate)
        => _objects[reference.Number] = (value, compression);

    /// <summary>The object the update holds under <paramref name="number" />, so an edit can read what an earlier edit wrote.</summary>
    public bool TryGet(int number, [NotNullWhen(true)] out PdfObject? value)
    {
        if (_objects.TryGetValue(number, out var entry))
        {
            value = entry.Value;
            return true;
        }

        value = null;
        return false;
    }

    public PdfReference Add(PdfObject value, PdfCompression compression = PdfCompression.Flate)
    {
        var reference = Allocate();
        Set(reference, value, compression);
        return reference;
    }

    /// <summary>A stream as a new object: the dictionary gets its length and filter when written.</summary>
    public PdfReference AddStream(PdfDictionary dictionary, ReadOnlyMemory<byte> data, PdfCompression compression = PdfCompression.Flate)
        => Add(new PdfStream(dictionary, data, null), compression);

    // IPdfObjectWriter: the same operations under the names a new file's writer has.

    void IPdfObjectWriter.Write(PdfReference reference, PdfObject value) => Set(reference, value);

    PdfReference IPdfObjectWriter.Write(PdfObject value) => Add(value);

    void IPdfObjectWriter.WriteStream(PdfReference reference, PdfDictionary dictionary, ReadOnlySpan<byte> data, PdfCompression compression)
        => Set(reference, new PdfStream(dictionary, data.ToArray(), null), compression);

    PdfReference IPdfObjectWriter.WriteStream(PdfDictionary dictionary, ReadOnlySpan<byte> data, PdfCompression compression)
        => AddStream(dictionary, data.ToArray(), compression);

    public byte[] ToArray()
    {
        using var output = new MemoryStream(_source.Data.Length + 4096);
        WriteTo(output);
        return output.ToArray();
    }

    /// <summary>The original file followed by the update. The output stream need not be seekable.</summary>
    public void WriteTo(Stream output)
    {
        var original = _source.Data;
        output.Write(original.Span);
        long position = original.Length;
        var buffer = new ArrayBufferWriter<byte>(16 * 1024);
        if (original.Length == 0 || original.Span[^1] is not ((byte)'\n' or (byte)'\r'))
            buffer.Write("\n"u8);

        // An encrypted source: the new objects go out under its key, as the reader will expect.
        var security = _source.Security;
        var offsets = new SortedDictionary<int, long>();
        foreach (var (number, (value, compression)) in _objects)
        {
            offsets[number] = position + buffer.WrittenCount;
            PdfNumber.WriteNumber(buffer, number);
            buffer.Write(" 0 obj\n"u8);
            var reference = new PdfReference(number);
            var encryptString = security is null ? null : new Func<byte[], byte[]>(bytes => security.EncryptString(bytes, reference));
            if (value is PdfStream stream)
                WriteStream(buffer, stream, compression, encryptString, security is null ? null : data => security.EncryptStream(data, reference, stream));
            else
                value.WriteTo(buffer, encryptString);
            buffer.Write("\nendobj\n"u8);
        }

        var xref = _source.CrossReference;
        var size = Math.Max(_next, _source.HighestObjectNumber + 1);
        var trailer = new PdfDictionary();
        foreach (var (key, value) in Trailer.Entries)
            trailer.Set(key.Value, value);
        trailer.Set("Size", size);
        if (trailer["Root"] is null && _source.Trailer["Root"] is { } root)
            trailer.Set("Root", root);
        if (trailer["Info"] is null && _source.Trailer["Info"] is { } info)
            trailer.Set("Info", info);
        if (trailer["ID"] is null && _source.Trailer["ID"] is { } id)
            trailer.Set("ID", id);
        if (trailer["Encrypt"] is null && _source.Trailer["Encrypt"] is { } encrypt)
            trailer.Set("Encrypt", encrypt);
        if (!_source.WasRepaired)
            trailer.Set("Prev", (double)xref.StartXref);

        var startXref = position + buffer.WrittenCount;
        if (xref.UsesXrefStream)
        {
            var number = _next++;
            trailer.Set("Size", Math.Max(size, number + 1));
            offsets[number] = startXref;
            WriteXrefStream(buffer, number, offsets, trailer);
        }
        else
        {
            WriteXrefTable(buffer, offsets, trailer);
        }

        buffer.Write("startxref\n"u8);
        PdfNumber.WriteNumber(buffer, startXref);
        buffer.Write("\n%%EOF\n"u8);
        output.Write(buffer.WrittenSpan);
    }

    private static void WriteStream(ArrayBufferWriter<byte> buffer, PdfStream stream, PdfCompression compression, Func<byte[], byte[]>? encryptString, Func<byte[], byte[]>? encryptStream)
    {
        var dictionary = new PdfDictionary();
        foreach (var (key, value) in stream.Entries)
        {
            if (key.Value is not ("Length" or "Filter"))
                dictionary.Set(key.Value, value);
        }

        ReadOnlySpan<byte> data = stream.Raw.Span;
        byte[]? compressed = null;
        if (stream["Filter"] is { } filter)
        {
            dictionary.Set("Filter", filter); // already encoded: written as is
        }
        else if (compression != PdfCompression.None)
        {
            compressed = Deflate(data, compression);
            data = compressed;
            dictionary.Set("Filter", "FlateDecode");
        }

        if (encryptStream is not null)
            data = encryptStream(data.ToArray());
        dictionary.Set("Length", data.Length);
        dictionary.WriteTo(buffer, encryptString);
        buffer.Write("\nstream\n"u8);
        buffer.Write(data);
        buffer.Write("\nendstream"u8);
    }

    private static byte[] Deflate(ReadOnlySpan<byte> data, PdfCompression compression)
    {
        // The compressor writes nothing for nothing, which is not a zlib stream.
        if (data.IsEmpty)
            return PdfFileWriter.EmptyZlib.ToArray();
        using var output = new MemoryStream(data.Length / 2 + 64);
        using (var zlib = new ZLibStream(output, compression == PdfCompression.FlateFastest ? CompressionLevel.Fastest : CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(data);
        return output.ToArray();
    }

    /// <summary>A classic table: one subsection per run of consecutive object numbers.</summary>
    private static void WriteXrefTable(ArrayBufferWriter<byte> buffer, SortedDictionary<int, long> offsets, PdfDictionary trailer)
    {
        buffer.Write("xref\n"u8);
        var numbers = offsets.Keys.ToArray();
        var i = 0;
        while (i < numbers.Length)
        {
            var start = i;
            while (i + 1 < numbers.Length && numbers[i + 1] == numbers[i] + 1)
                i++;
            PdfNumber.WriteNumber(buffer, numbers[start]);
            buffer.Write(" "u8);
            PdfNumber.WriteNumber(buffer, i - start + 1);
            buffer.Write("\n"u8);
            for (var k = start; k <= i; k++)
            {
                var span = buffer.GetSpan(20);
                Utf8Formatter.TryFormat(offsets[numbers[k]], span, out _, new StandardFormat('D', 10));
                " 00000 n \n"u8.CopyTo(span[10..]);
                buffer.Advance(20);
            }

            i++;
        }

        buffer.Write("trailer\n"u8);
        trailer.WriteTo(buffer);
        buffer.Write("\n"u8);
    }

    /// <summary>A cross-reference stream object with the trailer keys in its dictionary, /W [1 8 2], one /Index range per run.</summary>
    private static void WriteXrefStream(ArrayBufferWriter<byte> buffer, int number, SortedDictionary<int, long> offsets, PdfDictionary trailer)
    {
        var numbers = offsets.Keys.ToArray();
        var index = new PdfArray();
        var rows = new MemoryStream(numbers.Length * 11);
        Span<byte> row = stackalloc byte[11];
        var i = 0;
        while (i < numbers.Length)
        {
            var start = i;
            while (i + 1 < numbers.Length && numbers[i + 1] == numbers[i] + 1)
                i++;
            index.Add(numbers[start]).Add(i - start + 1);
            for (var k = start; k <= i; k++)
            {
                var offset = offsets[numbers[k]];
                row[0] = 1;
                for (var b = 0; b < 8; b++)
                    row[1 + b] = (byte)(offset >> (8 * (7 - b)));
                row[9] = 0;
                row[10] = 0;
                rows.Write(row);
            }

            i++;
        }

        var dictionary = new PdfDictionary().Set("Type", "XRef").Set("W", new PdfArray().Add(1).Add(8).Add(2)).Set("Index", index);
        foreach (var (key, value) in trailer.Entries)
            dictionary.Set(key.Value, value);
        var data = rows.ToArray();
        dictionary.Set("Length", data.Length);

        PdfNumber.WriteNumber(buffer, number);
        buffer.Write(" 0 obj\n"u8);
        dictionary.WriteTo(buffer);
        buffer.Write("\nstream\n"u8);
        buffer.Write(data);
        buffer.Write("\nendstream\nendobj\n"u8);
    }
}
