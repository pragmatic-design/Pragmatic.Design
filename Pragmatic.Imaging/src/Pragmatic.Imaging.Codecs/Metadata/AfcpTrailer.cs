using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     Keeps a JPEG's AFCP trailer (AXS File Concatenation Protocol) pointing at its records when the segments before the
///     image change size. The trailer lies after the image, possibly followed by other trailers, and ends with 12 bytes:
///     "AXS!" (big-endian) or "AXS*" (little-endian), the offset of its header from the start of the file, and a checksum.
///     The header repeats the signature, then a version and the number of entries; each 12-byte entry is a tag, a size and
///     the record's offset, again from the start of the file, as ExifTool's AFCP.pm reads it. A rewrite copies everything
///     after the first scan as it is, so every one of those offsets moves by however much the file grew or shrank.
/// </summary>
internal static class AfcpTrailer
{
    private const int RecordSize = 12;

    private static ReadOnlySpan<byte> Signature => "AXS"u8;

    /// <summary>
    ///     Corrects, in <paramref name="rewritten" />, the offsets of the trailer <paramref name="original" /> carries after
    ///     its first scan. A file without one, or with one whose header is not where its end says, is left as it is.
    /// </summary>
    public static void Follow(ReadOnlySpan<byte> original, byte[] rewritten)
    {
        var shift = (long)rewritten.Length - original.Length;
        if (shift == 0)
            return;
        JpegSegments.Read(original, out var scanStart, prefixOnly: true);
        if (Find(original, scanStart) is not { } found)
            return;
        var start = found.Start + shift;
        var end = found.End + shift;
        // The scan, and everything after it, moved by the same shift as the trailer.
        if (start < scanStart + shift || end + RecordSize > rewritten.Length)
            return;

        var trailer = rewritten.AsSpan((int)start, (int)(end + RecordSize - start));
        // Everything after the first scan is copied as it is; a trailer that is not the source's is not touched.
        if (!trailer.SequenceEqual(original.Slice(found.Start, trailer.Length)))
            return;
        var entries = trailer.Slice(RecordSize, found.Count * RecordSize);
        for (var i = 0; i < found.Count; i++)
        {
            var offset = entries.Slice(i * RecordSize + 8, 4);
            if (Read32(offset, found.BigEndian) + shift is < 0 or > uint.MaxValue)
                return;
        }

        for (var i = 0; i < found.Count; i++)
        {
            var offset = entries.Slice(i * RecordSize + 8, 4);
            Write32(offset, (uint)(Read32(offset, found.BigEndian) + shift), found.BigEndian);
        }

        Write32(trailer.Slice(trailer.Length - 8, 4), (uint)start, found.BigEndian);
    }

    // The last end record after the first scan whose header is where it says, with room for its entries before the end.
    private static (int Start, int End, int Count, bool BigEndian)? Find(ReadOnlySpan<byte> file, int scanStart)
    {
        if (scanStart >= file.Length)
            return null;
        var after = file[scanStart..];
        for (var at = after.LastIndexOf(Signature); at >= 0; at = at == 0 ? -1 : after[..at].LastIndexOf(Signature))
        {
            var end = scanStart + at;
            if (end + RecordSize > file.Length || file[end + 3] is not ((byte)'!' or (byte)'*'))
                continue;
            var bigEndian = file[end + 3] == '!';
            var start = Read32(file[(end + 4)..], bigEndian);
            if (start < scanStart || start + RecordSize > end || !file[(int)start..].StartsWith(file.Slice(end, 4)))
                continue;
            var count = Read16(file[((int)start + 6)..], bigEndian);
            if (start + RecordSize + (long)count * RecordSize > end)
                continue;
            return ((int)start, end, count, bigEndian);
        }

        return null;
    }

    private static ushort Read16(ReadOnlySpan<byte> data, bool bigEndian) =>
        bigEndian ? BinaryPrimitives.ReadUInt16BigEndian(data) : BinaryPrimitives.ReadUInt16LittleEndian(data);

    private static uint Read32(ReadOnlySpan<byte> data, bool bigEndian) =>
        bigEndian ? BinaryPrimitives.ReadUInt32BigEndian(data) : BinaryPrimitives.ReadUInt32LittleEndian(data);

    private static void Write32(Span<byte> data, uint value, bool bigEndian)
    {
        if (bigEndian)
            BinaryPrimitives.WriteUInt32BigEndian(data, value);
        else
            BinaryPrimitives.WriteUInt32LittleEndian(data, value);
    }
}
