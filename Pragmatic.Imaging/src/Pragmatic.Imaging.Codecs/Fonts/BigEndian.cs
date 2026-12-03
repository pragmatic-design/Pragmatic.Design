using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Fonts;

/// <summary>The big-endian reads every OpenType table is made of.</summary>
internal static class BigEndian
{
    public static ushort U16(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadUInt16BigEndian(data.Slice(offset, 2));

    public static short I16(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadInt16BigEndian(data.Slice(offset, 2));

    public static uint U32(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadUInt32BigEndian(data.Slice(offset, 4));

    public static int I32(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadInt32BigEndian(data.Slice(offset, 4));

    public static void WriteU16(Span<byte> data, int offset, ushort value) => BinaryPrimitives.WriteUInt16BigEndian(data.Slice(offset, 2), value);

    public static void WriteI16(Span<byte> data, int offset, short value) => BinaryPrimitives.WriteInt16BigEndian(data.Slice(offset, 2), value);

    public static void WriteU32(Span<byte> data, int offset, uint value) => BinaryPrimitives.WriteUInt32BigEndian(data.Slice(offset, 4), value);

    /// <summary>A four-character table tag as its string.</summary>
    public static string Tag(ReadOnlySpan<byte> data, int offset) => string.Create(4, data.Slice(offset, 4).ToArray(), static (span, bytes) =>
    {
        for (var i = 0; i < 4; i++)
            span[i] = (char)bytes[i];
    });
}
