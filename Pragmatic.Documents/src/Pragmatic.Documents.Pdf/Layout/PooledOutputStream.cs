using System.Buffers;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>
///     A write-only stream that keeps what is written in chunks rented from the shared pool and copies it once, into an
///     array of its exact length. A <see cref="MemoryStream" /> doubles its buffer as it grows and copies it again at the
///     end: for a file of a megabyte and a half that is four times its size allocated, for one array that is kept.
/// </summary>
/// <remarks>Chunks double from 64 KiB up to 1 MiB, so a large file takes a handful of them, and each size stays in the pool.</remarks>
internal sealed class PooledOutputStream : Stream
{
    private const int FirstChunk = 64 * 1024;
    private const int LargestChunk = 1024 * 1024;

    private readonly List<byte[]> _chunks = [];
    private int _used; // bytes written into the last chunk
    private long _length;

    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => _length;
    public override long Position { get => _length; set => throw new NotSupportedException(); }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        while (!buffer.IsEmpty)
        {
            if (_chunks.Count == 0 || _used == _chunks[^1].Length)
            {
                var size = _chunks.Count == 0 ? FirstChunk : Math.Min(_chunks[^1].Length * 2, LargestChunk);
                _chunks.Add(ArrayPool<byte>.Shared.Rent(size));
                _used = 0;
            }

            var last = _chunks[^1];
            var count = Math.Min(buffer.Length, last.Length - _used);
            buffer[..count].CopyTo(last.AsSpan(_used));
            _used += count;
            _length += count;
            buffer = buffer[count..];
        }
    }

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    public override void WriteByte(byte value) => Write([value]);

    /// <summary>Everything written, in one array of its length.</summary>
    public byte[] ToArray()
    {
        var result = GC.AllocateUninitializedArray<byte>(checked((int)_length));
        var at = 0;
        for (var i = 0; i < _chunks.Count; i++)
        {
            var count = i == _chunks.Count - 1 ? _used : _chunks[i].Length;
            _chunks[i].AsSpan(0, count).CopyTo(result.AsSpan(at));
            at += count;
        }

        return result;
    }

    public override void Flush()
    {
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        foreach (var chunk in _chunks)
            ArrayPool<byte>.Shared.Return(chunk);
        _chunks.Clear();
        base.Dispose(disposing);
    }
}
