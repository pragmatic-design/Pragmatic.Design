using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Jbig2;

/// <summary>The region segment information field (T.88 7.4.1): the region's size, its place on the page, and how it is combined there.</summary>
internal readonly record struct Jbig2RegionInfo(uint Width, uint Height, uint X, uint Y, Jbig2Combination Combination)
{
    public const int Length = 17;

    public static Jbig2RegionInfo Read(ReadOnlySpan<byte> data)
    {
        if (data.Length < Length)
            throw new ImageDecodeException("JBIG2: a region segment is cut short in its region information.");
        var combination = data[16] & 7;
        if (combination > (int)Jbig2Combination.Replace)
            throw new ImageDecodeException($"JBIG2: {combination} is not a combination operator.");
        return new Jbig2RegionInfo(
            BinaryPrimitives.ReadUInt32BigEndian(data),
            BinaryPrimitives.ReadUInt32BigEndian(data[4..]),
            BinaryPrimitives.ReadUInt32BigEndian(data[8..]),
            BinaryPrimitives.ReadUInt32BigEndian(data[12..]),
            (Jbig2Combination)combination);
    }
}
