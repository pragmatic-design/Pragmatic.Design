using System.Buffers;

namespace Pragmatic.Imaging.Codecs;

/// <summary>
///     A write-only stream for an encoder that learns its file's size only by writing it: the bytes gather in
///     arrays rented from the shared pool, and <see cref="ToArray" /> copies them once into an array of exactly
///     that size. A <see cref="MemoryStream" /> grows the same way but allocates every step of the growth and
///     then copies the last one, three to four times the file in all.
/// </summary>
internal sealed class PooledOutputStream : Stream
{
    private const int InitialSize = 64 * 1024;

    private byte[] _buffer = ArrayPool<byte>.Shared.Rent(InitialSize);
    private int _length;

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        if (buffer.Length > _buffer.Length - _length)
            Grow(buffer.Length);
        buffer.CopyTo(_buffer.AsSpan(_length));
        _length += buffer.Length;
    }

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    public override void WriteByte(byte value) => Write([value]);

    /// <summary>What was written, in an array of its length.</summary>
    public byte[] ToArray() => _buffer.AsSpan(0, _length).ToArray();

    private void Grow(int needed)
    {
        var required = (long)_length + needed;
        if (required > Array.MaxLength)
            throw new IOException($"An encoded file of {required} bytes is larger than an array can hold.");
        var size = (int)Math.Min(Math.Max(required, (long)_buffer.Length * 2), Array.MaxLength);
        var larger = ArrayPool<byte>.Shared.Rent(size);
        _buffer.AsSpan(0, _length).CopyTo(larger);
        ArrayPool<byte>.Shared.Return(_buffer);
        _buffer = larger;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _buffer.Length > 0)
        {
            ArrayPool<byte>.Shared.Return(_buffer);
            _buffer = [];
        }

        base.Dispose(disposing);
    }

    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => _length;
    public override long Position { get => _length; set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}
