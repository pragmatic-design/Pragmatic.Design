using System.Buffers.Binary;
using System.Text;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     An independent reading of a JPEG's AFCP trailer, as ExifTool's AFCP.pm reads it: the trailer's last 12 bytes are
///     "AXS!" (big-endian) or "AXS*", the offset of its header from the start of the file and a checksum; the header repeats
///     the signature, then a version and the number of 12-byte entries (tag, size, offset from the start of the file). Other
///     trailers can follow it, as in ExifTool.jpg, so its end is the last such record whose header is where it says.
/// </summary>
internal static class AfcpRecords
{
    /// <summary>Each record the trailer points at, as its tag and its bytes; none for a file without a trailer.</summary>
    public static List<string> Read(byte[] file)
    {
        if (Find(file) is not var (start, _, bigEndian))
            return [];
        var records = new List<string>();
        for (var i = 0; i < Count(file, start, bigEndian); i++)
        {
            var entry = file.AsSpan(start + 12 + 12 * i, 12);
            var size = (int)Read32(entry[4..], bigEndian);
            var offset = (int)Read32(entry[8..], bigEndian);
            records.Add($"{Encoding.ASCII.GetString(entry[..4])}: {Convert.ToHexString(file.AsSpan(offset, size))}");
        }

        return records;
    }

    /// <summary>A copy of the file with every offset the trailer holds set to zero: what is left does not move with the file.</summary>
    public static byte[] Unpointed(byte[] file)
    {
        var copy = file.ToArray();
        if (Find(file) is not var (start, end, bigEndian))
            return copy;
        for (var i = 0; i < Count(file, start, bigEndian); i++)
            copy.AsSpan(start + 12 + 12 * i + 8, 4).Clear();
        copy.AsSpan(end + 4, 4).Clear();
        return copy;
    }

    private static (int Start, int End, bool BigEndian)? Find(byte[] file)
    {
        for (var end = file.Length - 12; end >= 0; end--)
        {
            if (!file.AsSpan(end).StartsWith("AXS"u8) || file[end + 3] is not ((byte)'!' or (byte)'*'))
                continue;
            var bigEndian = file[end + 3] == '!';
            var start = Read32(file.AsSpan(end + 4), bigEndian);
            if (start + 12 <= end && file.AsSpan((int)start, 4).SequenceEqual(file.AsSpan(end, 4)))
                return ((int)start, end, bigEndian);
        }

        return null;
    }

    private static int Count(byte[] file, int start, bool bigEndian) => bigEndian
        ? BinaryPrimitives.ReadUInt16BigEndian(file.AsSpan(start + 6))
        : BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(start + 6));

    private static uint Read32(ReadOnlySpan<byte> data, bool bigEndian) =>
        bigEndian ? BinaryPrimitives.ReadUInt32BigEndian(data) : BinaryPrimitives.ReadUInt32LittleEndian(data);
}
