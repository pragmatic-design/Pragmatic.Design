using System.Buffers;
using System.IO.Compression;
using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Writing;

// Object streams (ISO 32000-1 §7.5.7) and the cross-reference stream they need (§7.5.8). Every object that is not a
// stream is written into a batch; a full batch becomes one compressed stream, its objects listed at its head. A
// tagged document has an object per structure element, a cell of a table each: alone, each object is its header,
// its trailer and a line of the cross-reference table, larger than what it says.
internal sealed partial class PdfFileWriter
{
    // Objects per object stream: enough for Flate to find the repetition between structure elements, few enough that
    // a reader inflates little to reach one of them.
    private const int ObjectsPerStream = 100;

    private readonly PdfCompression? _objectStreams;

    // The objects of the batch, and its head of numbers and offsets; made only with object streams on. The batch also
    // holds the cross-reference stream's rows at the end, when they are not compressed.
    private readonly PooledByteWriter? _batch;
    private readonly PooledByteWriter? _batchHead;
    private readonly List<(int Number, int Offset)> _batched = [];

    // An object in a closed object stream has, in _offsets, its stream and its place in it, below InObjectStream: the
    // table needs no second list as long as the file's objects.
    private static long Contained(int stream, int index) => InObjectStream - 1 - ((long)stream * ObjectsPerStream + index);

    private static (int Stream, int Index) Container(long offset)
    {
        var place = InObjectStream - 1 - offset;
        return ((int)(place / ObjectsPerStream), (int)(place % ObjectsPerStream));
    }

    /// <summary>Starts the next object of the batch: the caller writes its body into the returned buffer, then <see cref="EndCompressed" />.</summary>
    private IBufferWriter<byte> BeginCompressed(PdfReference reference)
    {
        if (_finished)
            throw new InvalidOperationException("The file is finished.");
        if (reference.Number <= 0 || reference.Number >= _offsets.Count)
            throw new ArgumentOutOfRangeException(nameof(reference), reference, "The object was not allocated by this writer.");
        if (_offsets[reference.Number] != Unwritten)
            throw new InvalidOperationException($"Object {reference.Number} was already written.");
        if (reference.Generation != 0)
            throw new ArgumentException("An object in an object stream has generation 0.", nameof(reference));

        _offsets[reference.Number] = InObjectStream;
        _batched.Add((reference.Number, _batch!.WrittenCount));
        return _batch;
    }

    private void EndCompressed()
    {
        _batch!.Write("\n"u8);
        if (_batched.Count == ObjectsPerStream)
            WriteObjectStream();
    }

    /// <summary>Writes the batch as one object stream: the object numbers and offsets first, then the objects.</summary>
    private void WriteObjectStream()
    {
        if (_batched.Count == 0)
            return;

        var stream = Allocate();
        var head = _batchHead!;
        head.ResetWrittenCount();
        foreach (var (number, offset) in _batched)
        {
            PdfNumber.WriteNumber(head, number);
            head.Write(" "u8);
            PdfNumber.WriteNumber(head, offset);
            head.Write(" "u8);
        }

        for (var i = 0; i < _batched.Count; i++)
            _offsets[_batched[i].Number] = Contained(stream.Number, i);

        var dictionary = new PdfDictionary().Set("Type", "ObjStm").Set("N", _batched.Count).Set("First", head.WrittenCount);
        _batched.Clear();
        // A stream object, so it is written on its own, encrypted as a whole when the file is.
        WriteStream(stream, dictionary, head.WrittenSpan, _batch!.WrittenSpan, _objectStreams!.Value);
        _batch.ResetWrittenCount();
    }

    /// <summary>
    ///     Ends the file with a cross-reference stream, an object of its own that lists itself: a free head, each object
    ///     on its own by its offset, each object in an object stream by the stream and its place in it.
    /// </summary>
    private void FinishWithCrossReferenceStream(PdfReference catalog, PdfReference? info)
    {
        Flush();
        _offsets.Add(Unwritten);
        var reference = new PdfReference(_offsets.Count - 1);
        var startXref = _position;
        _offsets[reference.Number] = startXref;

        // The widest field the entries need: an offset, or an object stream's number, which is below the object count.
        var largest = Math.Max(startXref, _offsets.Count);
        var width = 1;
        while (width < 8 && largest >> (8 * width) != 0)
            width++;

        // The rows go to the compressor a chunk at a time: a table of tens of thousands of objects is never held whole.
        // Uncompressed, its length must precede it, so the rows gather in the batch, free since Finish wrote the last one.
        var dictionary = Trailer(catalog, info).Set("Type", "XRef").Set("W", new PdfArray().Add(1).Add(width).Add(2));
        var compression = _objectStreams!.Value;
        var rows = _batch!;
        ZLibStream? zlib = null;
        if (compression == PdfCompression.None)
        {
            rows.ResetWrittenCount();
        }
        else
        {
            _compressed.ResetWrittenCount();
            zlib = new ZLibStream(new BufferWriterStream(_compressed), Level(compression), leaveOpen: true);
            dictionary.Set("Filter", "FlateDecode");
        }

        var row = 1 + width + 2;
        Span<byte> chunk = stackalloc byte[row * 256];
        var filled = 0;
        for (var i = 0; i < _offsets.Count; i++)
        {
            var span = chunk.Slice(filled, row);
            var offset = _offsets[i];
            if (i == 0)
            {
                Entry(span, 0, 0, 0xFFFF, width);
            }
            else if (offset < InObjectStream)
            {
                var (stream, index) = Container(offset);
                Entry(span, 2, stream, index, width);
            }
            else
            {
                Entry(span, 1, offset, 0, width);
            }

            filled += row;
            if (filled == chunk.Length)
            {
                WriteRows(zlib, rows, chunk);
                filled = 0;
            }
        }

        WriteRows(zlib, rows, chunk[..filled]);
        zlib?.Dispose();
        ReadOnlySpan<byte> body = zlib is null ? rows.WrittenSpan : _compressed.WrittenSpan;

        // Never encrypted, the stream nor its dictionary's strings: a reader needs it to find the encryption dictionary.
        dictionary.Set("Length", body.Length);
        PdfNumber.WriteNumber(_buffer, reference.Number);
        _buffer.Write(" 0 obj\n"u8);
        dictionary.WriteTo(_buffer);
        _buffer.Write("\nstream\n"u8);
        Flush();
        Emit(body);
        _buffer.Write("\nendstream\nendobj"u8);
        EndFile(startXref);
    }

    private static void WriteRows(ZLibStream? zlib, PooledByteWriter rows, ReadOnlySpan<byte> bytes)
    {
        if (zlib is null)
            rows.Write(bytes);
        else
            zlib.Write(bytes);
    }

    // One entry: its type in a byte, the second field big-endian in width bytes, the third in two.
    private static void Entry(Span<byte> span, byte type, long second, int third, int width)
    {
        span[0] = type;
        for (var b = 0; b < width; b++)
            span[1 + b] = (byte)(second >> (8 * (width - 1 - b)));
        span[1 + width] = (byte)(third >> 8);
        span[2 + width] = (byte)third;
    }
}
