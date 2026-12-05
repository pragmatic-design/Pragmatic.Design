using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     A TIFF directory read as the file stores it, for a writer that must copy what it does not change: every entry, a type
///     TIFF does not define included, with the bytes of its field, and the offset of the next directory.
/// </summary>
internal sealed class TiffTable
{
    private TiffTable(long offset, List<TiffField> fields, uint next)
    {
        Offset = offset;
        Fields = fields;
        Next = next;
    }

    public long Offset { get; }

    public List<TiffField> Fields { get; }

    /// <summary>The offset of the next directory in the chain, 0 for none.</summary>
    public uint Next { get; }

    /// <summary>The bytes the table itself takes: the count, the entries and the next directory's offset.</summary>
    public long Length => 2 + 12L * Fields.Count + 4;

    /// <summary>The directory at <paramref name="offset" />; null when its table does not lie inside the file.</summary>
    public static TiffTable? Read(ReadOnlySpan<byte> tiff, long offset, bool bigEndian)
    {
        if (offset <= 0 || offset > tiff.Length - 2)
            return null;
        int count = U16(tiff[(int)offset..], bigEndian);
        var end = offset + 2 + 12L * count;
        if (end + 4 > tiff.Length)
            return null;

        var fields = new List<TiffField>(count);
        for (var i = 0; i < count; i++)
        {
            var entry = tiff.Slice((int)offset + 2 + 12 * i, 12);
            var type = U16(entry[2..], bigEndian);
            var valueCount = U32(entry[4..], bigEndian);
            var size = ExifEntry.SizeOf((ExifType)type);
            var length = size == 0 ? -1 : (long)size * valueCount;
            var valueOffset = length > 4 ? U32(entry[8..], bigEndian) : -1L;
            fields.Add(new TiffField(U16(entry, bigEndian), type, valueCount, entry[8..].ToArray(), valueOffset, length));
        }

        return new TiffTable(offset, fields, U32(tiff[(int)end..], bigEndian));
    }

    public static ushort U16(ReadOnlySpan<byte> data, bool bigEndian) =>
        bigEndian ? BinaryPrimitives.ReadUInt16BigEndian(data) : BinaryPrimitives.ReadUInt16LittleEndian(data);

    public static uint U32(ReadOnlySpan<byte> data, bool bigEndian) =>
        bigEndian ? BinaryPrimitives.ReadUInt32BigEndian(data) : BinaryPrimitives.ReadUInt32LittleEndian(data);
}
