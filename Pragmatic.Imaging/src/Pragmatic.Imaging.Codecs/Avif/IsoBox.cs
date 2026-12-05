using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Avif;

/// <summary>
///     One box of an ISOBMFF file (ISO/IEC 14496-12, 4.2): a 32-bit size, a four-character type, a 64-bit size after them
///     when the first is 1, and a 16-byte user type when the type is <c>uuid</c>. A size of 0 runs to the end of what
///     contains the box. Positions are offsets in the file.
/// </summary>
/// <param name="Type">The type, its four characters as a big-endian number.</param>
/// <param name="Payload">Where the payload starts, after the header.</param>
/// <param name="End">Where the box ends.</param>
internal readonly record struct IsoBox(uint Type, int Payload, int End)
{
    public int Length => End - Payload;

    /// <summary>The box at <paramref name="position" />, which must end by <paramref name="end" />.</summary>
    public static IsoBox At(ReadOnlySpan<byte> data, int position, int end)
    {
        if (end - position < 8)
            throw new ImageDecodeException("AVIF: a box header runs past the end of what contains it.");
        var size = (ulong)BinaryPrimitives.ReadUInt32BigEndian(data[position..]);
        var type = BinaryPrimitives.ReadUInt32BigEndian(data[(position + 4)..]);
        var header = 8;
        if (size == 1)
        {
            if (end - position < 16)
                throw new ImageDecodeException("AVIF: a box header runs past the end of what contains it.");
            size = BinaryPrimitives.ReadUInt64BigEndian(data[(position + 8)..]);
            header = 16;
        }
        else if (size == 0)
        {
            size = (ulong)(end - position);
        }

        if (type == Type4("uuid"u8))
            header += 16;
        if (size < (ulong)header)
            throw new ImageDecodeException("AVIF: a box is smaller than its own header.");
        if (size > (ulong)(end - position))
            throw new ImageDecodeException("AVIF: a box runs past the end of what contains it.");
        return new IsoBox(type, position + header, position + (int)size);
    }

    /// <summary>A four-character code as the number <see cref="Type" /> compares with.</summary>
    public static uint Type4(ReadOnlySpan<byte> code) => BinaryPrimitives.ReadUInt32BigEndian(code);

    /// <summary>A four-character code as text, for a message.</summary>
    public static string Name(uint type) =>
        string.Create(4, type, static (chars, t) =>
        {
            for (var i = 0; i < 4; i++)
            {
                var c = (char)((t >> (24 - (8 * i))) & 0xFF);
                chars[i] = c is >= ' ' and <= '~' ? c : '?';
            }
        });
}
