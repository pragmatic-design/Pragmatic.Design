using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Avif;

/// <summary>
///     Reads the big-endian fields of an ISOBMFF box payload (ISO/IEC 14496-12) from a position that only moves forward.
///     Every read is checked against the end of the payload: a field that would run past it is a damaged file, refused
///     with an <see cref="ImageDecodeException" />, never an index out of range.
/// </summary>
internal ref struct IsoReader
{
    private readonly ReadOnlySpan<byte> _data;
    private readonly int _end;

    /// <param name="data">The whole file, so that positions stay file offsets.</param>
    /// <param name="start">Where the payload starts.</param>
    /// <param name="end">Where the payload ends.</param>
    public IsoReader(ReadOnlySpan<byte> data, int start, int end)
    {
        _data = data;
        Position = start;
        _end = end;
    }

    public int Position { get; private set; }

    public readonly int Remaining => _end - Position;

    public byte U8() => Take(1)[0];

    public ushort U16() => BinaryPrimitives.ReadUInt16BigEndian(Take(2));

    public uint U32() => BinaryPrimitives.ReadUInt32BigEndian(Take(4));

    public ulong U64() => BinaryPrimitives.ReadUInt64BigEndian(Take(8));

    /// <summary>An unsigned field of 0, 4 or 8 bytes, the widths <c>iloc</c> declares its offsets and lengths in.</summary>
    public ulong Sized(int bytes) => bytes switch
    {
        0 => 0,
        4 => U32(),
        8 => U64(),
        _ => throw new ImageDecodeException($"AVIF: a field of {bytes} bytes; the container allows 0, 4 or 8."),
    };

    /// <summary>The version and flags that open a full box.</summary>
    public (int Version, int Flags) FullBox()
    {
        var word = U32();
        return ((int)(word >> 24), (int)(word & 0xFFFFFF));
    }

    /// <summary>A null-terminated UTF-8 string; one the payload ends inside is read to the end, as the container's readers do.</summary>
    public string Text()
    {
        var rest = _data[Position.._end];
        var nul = rest.IndexOf((byte)0);
        var length = nul < 0 ? rest.Length : nul;
        var text = System.Text.Encoding.UTF8.GetString(rest[..length]);
        Position += nul < 0 ? length : length + 1;
        return text;
    }

    public ReadOnlySpan<byte> Take(int count)
    {
        if (count < 0 || count > Remaining)
            throw new ImageDecodeException("AVIF: a box ends inside one of its fields.");
        var field = _data.Slice(Position, count);
        Position += count;
        return field;
    }

    public readonly ReadOnlySpan<byte> Rest() => _data[Position.._end];
}
