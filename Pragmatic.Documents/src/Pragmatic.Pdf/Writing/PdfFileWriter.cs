using System.Buffers;
using System.Buffers.Text;
using System.IO.Compression;
using System.Security.Cryptography;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Security;

namespace Pragmatic.Pdf.Writing;

/// <summary>
///     Writes a PDF file to a stream one indirect object at a time, keeping only the cross-reference
///     offsets: what a document holds in memory does not depend on how many pages it has already
///     written. The stream need not be seekable; the writer counts what it has written.
/// </summary>
/// <remarks>
///     The file is PDF 1.7 with a classic cross-reference table, the form every reader takes, unless the
///     writer is made with object streams: then every object that is not a stream goes into a compressed
///     object stream, and the cross-reference is a stream too (§7.5.7, §7.5.8). The identifier in the
///     trailer is the SHA-256 of everything written before it, so the same objects in the same order give
///     the same file: deterministic without a clock in it.
/// </remarks>
internal sealed partial class PdfFileWriter : IPdfObjectWriter, IDisposable
{
    // "%PDF-1.7", then a comment of four bytes above 127 so transfer tools treat the file as binary (§7.5.2).
    private static readonly byte[] Header = [(byte)'%', (byte)'P', (byte)'D', (byte)'F', (byte)'-', (byte)'1', (byte)'.', (byte)'7', (byte)'\n', (byte)'%', 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n'];

    // What _offsets holds for an object that has a number but is not written yet, and for one written into an object stream.
    private const long Unwritten = -1;
    private const long InObjectStream = -2;

    private readonly Stream _output;
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    private readonly ArrayBufferWriter<byte> _buffer = new(4096);
    private readonly ArrayBufferWriter<byte> _compressed = new(16 * 1024); // reused by every compressed stream
    private readonly OffsetTable _offsets = new(); // index: object number; 0 is the free-list head
    private long _position;
    private bool _finished;
    private StandardSecurityHandler? _security;
    private PdfReference? _encryptDictionary;
    private PdfReference? _direct;

    /// <param name="output">Where the file goes; it need not be seekable.</param>
    /// <param name="objectStreams">
    ///     How to compress the object streams that every object but a stream then goes into, with a cross-reference
    ///     stream; null for a classic file, every object on its own and a cross-reference table.
    /// </param>
    public PdfFileWriter(Stream output, PdfCompression? objectStreams = null)
    {
        _output = output;
        _offsets.Add(Unwritten);
        _objectStreams = objectStreams;
        // Only a writer that batches pays for the batch.
        if (objectStreams is not null)
        {
            _batch = new PooledByteWriter(16 * 1024);
            _batchHead = new PooledByteWriter(1024);
        }

        Emit(Header);
    }

    /// <summary>
    ///     Encrypts everything written from here on with AES-256 (revision 6): strings and streams under
    ///     the file key, the /Encrypt dictionary itself written plain and named in the trailer. Call before
    ///     the first object.
    /// </summary>
    public void UseStandardEncryption(string userPassword, string ownerPassword, int permissions)
    {
        if (_security is not null)
            throw new InvalidOperationException("Encryption is already set up.");
        for (var i = 1; i < _offsets.Count; i++)
        {
            if (_offsets[i] != Unwritten)
                throw new InvalidOperationException("Encryption must be set up before any object is written.");
        }

        var (handler, dictionary) = StandardSecurityHandler.CreateAes256(userPassword, ownerPassword, permissions);
        _encryptDictionary = Allocate();
        BeginObject(_encryptDictionary.Value);
        dictionary.WriteTo(_buffer); // its strings are the keys to the rest: never encrypted
        EndObject();
        _security = handler;
    }

    public bool IsEncrypted => _security is not null;

    /// <summary>How many objects have been allocated so far.</summary>
    public int ObjectCount => _offsets.Count - 1;

    /// <summary>Reserves an object number, to be written later: a page tree that must be referenced before it is complete, a stream whose content comes at the end.</summary>
    public PdfReference Allocate()
    {
        _offsets.Add(Unwritten);
        return new PdfReference(_offsets.Count - 1);
    }

    /// <summary>Writes an object allocated earlier.</summary>
    public void Write(PdfReference reference, PdfObject value)
    {
        if (_objectStreams is not null)
        {
            // Inside an object stream a string is not encrypted on its own: the stream is, as a whole (§7.6.2).
            value.WriteTo(BeginCompressed(reference));
            EndCompressed();
            return;
        }

        BeginObject(reference);
        value.WriteTo(_buffer, StringEncryptor(reference));
        EndObject();
    }

    /// <summary>
    ///     Allocates and writes an object on its own, outside any object stream, for the catalog: a reader looks it up
    ///     before it has the key to decrypt anything, PdfPig among them, and an encrypted object stream is unreadable then.
    /// </summary>
    public PdfReference WriteOnItsOwn(PdfObject value)
    {
        var reference = Allocate();
        BeginObject(reference);
        value.WriteTo(_buffer, StringEncryptor(reference));
        EndObject();
        return reference;
    }

    /// <summary>
    ///     Starts an object allocated earlier whose body the caller formats into the returned buffer, for objects written
    ///     by the thousand, as a tagged table's structure elements, where building each as a dictionary first costs more
    ///     than the object. A string goes through <see cref="WriteDirectValue" />, which encrypts it when it has to be.
    ///     <see cref="EndDirectObject" /> ends it.
    /// </summary>
    public IBufferWriter<byte> BeginDirectObject(PdfReference reference)
    {
        if (_direct is not null)
            throw new InvalidOperationException("A direct object is already open.");
        _direct = reference;
        if (_objectStreams is not null)
            return BeginCompressed(reference);
        BeginObject(reference);
        return _buffer;
    }

    /// <summary>Writes a value inside the open direct object, its strings encrypted under that object's key when the file is encrypted and the object is not in an object stream.</summary>
    public void WriteDirectValue(PdfObject value)
    {
        var reference = _direct ?? throw new InvalidOperationException("No direct object is open.");
        if (_batch is not null)
            value.WriteTo(_batch);
        else
            value.WriteTo(_buffer, StringEncryptor(reference));
    }

    public void EndDirectObject()
    {
        if (_direct is null)
            throw new InvalidOperationException("No direct object is open.");
        _direct = null;
        if (_objectStreams is not null)
            EndCompressed();
        else
            EndObject();
    }

    // The closure is made only when the file is encrypted: one capturing the parameter here would be allocated on
    // every call, encrypted or not, since the compiler builds it at the method's entry.
    private Func<byte[], byte[]>? StringEncryptor(PdfReference reference)
        => _security is { } security ? Encryptor(security, reference) : null;

    private static Func<byte[], byte[]> Encryptor(StandardSecurityHandler security, PdfReference reference)
        => bytes => security.EncryptString(bytes, reference);

    /// <summary>Allocates and writes an object in one step.</summary>
    public PdfReference Write(PdfObject value)
    {
        var reference = Allocate();
        Write(reference, value);
        return reference;
    }

    /// <summary>
    ///     Writes a stream object: the dictionary gets <c>/Length</c> and, when compressed, <c>/Filter
    ///     /FlateDecode</c>. The data is compressed into the writer's own buffer first, since the length
    ///     must precede it.
    /// </summary>
    public void WriteStream(PdfReference reference, PdfDictionary dictionary, ReadOnlySpan<byte> data, PdfCompression compression = PdfCompression.Flate)
        => WriteStream(reference, dictionary, [], data, compression);

    // The data in two parts, written as one: an object stream's head and its objects, without copying them together first.
    private void WriteStream(PdfReference reference, PdfDictionary dictionary, ReadOnlySpan<byte> head, ReadOnlySpan<byte> data, PdfCompression compression)
    {
        BeginObject(reference);
        ReadOnlySpan<byte> body;
        if (compression == PdfCompression.None && head.IsEmpty)
        {
            body = data;
        }
        else if (compression == PdfCompression.None)
        {
            _compressed.ResetWrittenCount();
            _compressed.Write(head);
            _compressed.Write(data);
            body = _compressed.WrittenSpan;
        }
        else
        {
            Deflate(head, data, compression);
            dictionary.Set("Filter", "FlateDecode");
            body = _compressed.WrittenSpan;
        }

        // Encrypted after compression: the reader decrypts, then inflates.
        byte[]? sealedBody = _security?.EncryptStream(body, reference);
        if (sealedBody is not null)
            body = sealedBody;
        dictionary.Set("Length", body.Length);
        dictionary.WriteTo(_buffer, StringEncryptor(reference));
        _buffer.Write("\nstream\n"u8);
        // The body goes straight to the output: through the buffer, the buffer would grow to the largest stream.
        Flush();
        Emit(body);
        _buffer.Write("\nendstream"u8);
        EndObject();
    }

    public PdfReference WriteStream(PdfDictionary dictionary, ReadOnlySpan<byte> data, PdfCompression compression = PdfCompression.Flate)
    {
        var reference = Allocate();
        WriteStream(reference, dictionary, data, compression);
        return reference;
    }

    /// <summary>Writes the cross-reference table, or stream, and the trailer. Every allocated object must have been written.</summary>
    public void Finish(PdfReference catalog, PdfReference? info)
    {
        if (_finished)
            throw new InvalidOperationException("The file is already finished.");
        if (_direct is not null)
            throw new InvalidOperationException("A direct object is still open.");
        if (_objectStreams is not null)
            WriteObjectStream();
        _finished = true;

        for (var i = 1; i < _offsets.Count; i++)
        {
            if (_offsets[i] == Unwritten)
                throw new InvalidOperationException($"Object {i} was allocated but never written.");
        }

        if (_objectStreams is not null)
        {
            FinishWithCrossReferenceStream(catalog, info);
            return;
        }

        var startXref = _position;
        _buffer.Write("xref\n0 "u8);
        PdfNumber.WriteNumber(_buffer, _offsets.Count);
        _buffer.Write("\n0000000000 65535 f \n"u8);
        for (var i = 1; i < _offsets.Count; i++)
        {
            var span = _buffer.GetSpan(20);
            Utf8Formatter.TryFormat(_offsets[i], span, out _, new StandardFormat('D', 10));
            " 00000 n \n"u8.CopyTo(span[10..]);
            _buffer.Advance(20);
        }

        Flush();
        _buffer.Write("trailer\n"u8);
        Trailer(catalog, info).WriteTo(_buffer);
        EndFile(startXref);
    }

    /// <summary>
    ///     The trailer's entries, for the trailer or the cross-reference stream's dictionary. The identifier closes over
    ///     everything written so far: same content, same ID, same file.
    /// </summary>
    private PdfDictionary Trailer(PdfReference catalog, PdfReference? info)
    {
        Span<byte> digest = stackalloc byte[32];
        _hash.GetCurrentHash(digest);
        var id = new PdfString(digest[..16].ToArray());

        var trailer = new PdfDictionary()
            .Set("Size", _offsets.Count)
            .Set("Root", catalog)
            .Set("ID", new PdfArray(id, id));
        if (info is { } infoReference)
            trailer.Set("Info", infoReference);
        if (_encryptDictionary is { } encrypt)
            trailer.Set("Encrypt", encrypt);
        return trailer;
    }

    private void EndFile(long startXref)
    {
        _buffer.Write("\nstartxref\n"u8);
        PdfNumber.WriteNumber(_buffer, startXref);
        _buffer.Write("\n%%EOF\n"u8);
        Flush();
    }

    public void Dispose()
    {
        _hash.Dispose();
        _offsets.Dispose();
        _batch?.Dispose();
        _batchHead?.Dispose();
    }

    private void BeginObject(PdfReference reference)
    {
        if (_finished)
            throw new InvalidOperationException("The file is finished.");
        if (reference.Number <= 0 || reference.Number >= _offsets.Count)
            throw new ArgumentOutOfRangeException(nameof(reference), reference, "The object was not allocated by this writer.");
        if (_offsets[reference.Number] != Unwritten)
            throw new InvalidOperationException($"Object {reference.Number} was already written.");

        _offsets[reference.Number] = _position;
        PdfNumber.WriteNumber(_buffer, reference.Number);
        _buffer.Write(" 0 obj\n"u8);
    }

    private void EndObject()
    {
        _buffer.Write("\nendobj\n"u8);
        Flush();
    }

    private void Flush()
    {
        if (_buffer.WrittenCount == 0)
            return;
        Emit(_buffer.WrittenSpan);
        _buffer.ResetWrittenCount();
    }

    private void Emit(ReadOnlySpan<byte> bytes)
    {
        _output.Write(bytes);
        _hash.AppendData(bytes);
        _position += bytes.Length;
    }

    private static CompressionLevel Level(PdfCompression compression)
        => compression == PdfCompression.FlateFastest ? CompressionLevel.Fastest : CompressionLevel.Optimal;

    /// <summary>Compresses into the shared buffer, which keeps its capacity from one stream to the next.</summary>
    private void Deflate(ReadOnlySpan<byte> head, ReadOnlySpan<byte> data, PdfCompression compression)
    {
        _compressed.ResetWrittenCount();
        using var zlib = new ZLibStream(new BufferWriterStream(_compressed), Level(compression), leaveOpen: true);
        zlib.Write(head);
        zlib.Write(data);
    }

    /// <summary>A write-only stream over a buffer writer, for the compressor to write into.</summary>
    private sealed class BufferWriterStream(ArrayBufferWriter<byte> writer) : Stream
    {
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => writer.WrittenCount;
        public override long Position { get => writer.WrittenCount; set => throw new NotSupportedException(); }

        public override void Write(ReadOnlySpan<byte> buffer) => writer.Write(buffer);

        public override void Write(byte[] buffer, int offset, int count) => writer.Write(buffer.AsSpan(offset, count));

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
