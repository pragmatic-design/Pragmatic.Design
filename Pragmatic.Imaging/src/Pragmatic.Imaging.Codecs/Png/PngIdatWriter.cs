using System.Buffers;
using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Png;

/// <summary>
///     A sink for the deflater: compressed bytes arrive here and leave as IDAT chunks of a fixed size,
///     each with its length and CRC, so the whole compressed stream never has to be held to be chunked.
///     The chunk buffer is rented and given back on dispose, so an encode allocates no managed copy of
///     its output. An APNG frame after the first leaves as fdAT chunks instead, each led by its sequence number.
/// </summary>
internal sealed class PngIdatWriter : Stream
{
    private const int ChunkSize = 64 * 1024;

    private readonly Stream _output;
    private byte[] _chunk = ArrayPool<byte>.Shared.Rent(ChunkSize);
    private int _filled;
    // The next fdAT chunk's sequence number, or -1 for IDAT chunks: one field, so that a still PNG's writer allocates no
    // more than it did before APNG.
    private int _sequence = -1;

    public PngIdatWriter(Stream output) => _output = output;

    /// <summary>A writer of fdAT chunks, numbered from <paramref name="sequence" />.</summary>
    public static PngIdatWriter FrameData(Stream output, int sequence)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sequence);
        return new PngIdatWriter(output) { _sequence = sequence, _filled = 4 };
    }

    /// <summary>The sequence number the next fdAT chunk would take.</summary>
    public int Sequence => _sequence;

    private int Prefix => _sequence < 0 ? 0 : 4;

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        while (buffer.Length > 0)
        {
            var count = Math.Min(ChunkSize - _filled, buffer.Length);
            buffer[..count].CopyTo(_chunk.AsSpan(_filled));
            _filled += count;
            buffer = buffer[count..];
            if (_filled == ChunkSize)
                FlushChunk();
        }
    }

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    /// <summary>Writes what is pending as a last, shorter IDAT. Call once, after the deflater is done.</summary>
    public void Finish()
    {
        if (_filled > Prefix)
            FlushChunk();
    }

    private void FlushChunk()
    {
        if (_sequence < 0)
        {
            PngChunkWriter.Write(_output, PngChunk.Idat, _chunk.AsSpan(0, _filled));
            _filled = 0;
            return;
        }

        BinaryPrimitives.WriteInt32BigEndian(_chunk, _sequence++);
        PngChunkWriter.Write(_output, PngChunk.Fdat, _chunk.AsSpan(0, _filled));
        _filled = 4;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _chunk.Length > 0)
        {
            ArrayPool<byte>.Shared.Return(_chunk);
            _chunk = [];
        }

        base.Dispose(disposing);
    }

    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}
