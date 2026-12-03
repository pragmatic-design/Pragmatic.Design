using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Ico;

/// <summary>One image of an icon or cursor, as its directory describes it: the size, the bit depth, and where its bytes are.</summary>
internal readonly record struct IcoEntry(int Width, int Height, int BitCount, int Offset, int Length)
{
    public const int HeaderSize = 6;
    public const int Size = 16;

    /// <summary>Whether the bytes start like an icon (type 1) or a cursor (type 2) with at least one image.</summary>
    public static bool HasSignature(ReadOnlySpan<byte> data) =>
        data.Length >= HeaderSize && data[0] == 0 && data[1] == 0 && data[2] is 1 or 2 && data[3] == 0 &&
        BinaryPrimitives.ReadUInt16LittleEndian(data[4..]) > 0;

    /// <summary>
    ///     The image a reader shows: the largest, then the deepest of those. A width or height byte of 0 is 256. A cursor
    ///     keeps its hotspot where an icon keeps its planes and bit count, so a cursor's entries are told apart by size only.
    /// </summary>
    /// <exception cref="ImageDecodeException">The directory is truncated or names no image.</exception>
    public static IcoEntry Largest(ReadOnlySpan<byte> data)
    {
        if (!HasSignature(data))
            throw new ImageDecodeException("ICO: the file does not start like an icon or a cursor.");
        var cursor = data[2] == 2;
        var count = BinaryPrimitives.ReadUInt16LittleEndian(data[4..]);
        if (data.Length < HeaderSize + count * Size)
            throw new ImageDecodeException("ICO: the directory is truncated.");
        IcoEntry? best = null;
        for (var i = 0; i < count; i++)
        {
            var entry = data.Slice(HeaderSize + i * Size, Size);
            var candidate = new IcoEntry(
                entry[0] == 0 ? 256 : entry[0],
                entry[1] == 0 ? 256 : entry[1],
                cursor ? 0 : BinaryPrimitives.ReadUInt16LittleEndian(entry[6..]),
                (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(entry[12..]), int.MaxValue),
                (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(entry[8..]), int.MaxValue));
            if (best is not { } current || Larger(candidate, current))
                best = candidate;
        }

        return best!.Value;
    }

    private static bool Larger(in IcoEntry candidate, in IcoEntry current)
    {
        var area = (long)candidate.Width * candidate.Height;
        var currentArea = (long)current.Width * current.Height;
        return area > currentArea || area == currentArea && candidate.BitCount > current.BitCount;
    }
}
