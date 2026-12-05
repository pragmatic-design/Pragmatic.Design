using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     Photoshop image resources with the IPTC one (0x0404) replaced and every other kept as it was. The IPTC digest
///     (0x0425), the MD5 of the IPTC block by which Photoshop tells whether another program changed it, is brought up to date
///     when present, so the new block is not taken for a stale one.
/// </summary>
internal static class PhotoshopResources
{
    private const ushort Iptc = 0x0404;
    private const ushort IptcDigest = 0x0425;

    /// <summary>
    ///     The resources with <paramref name="block" /> as the IPTC one, added at the end when there was none unless
    ///     <paramref name="addWhenMissing" /> is false (a TIFF, whose IPTC has a tag of its own); an empty block removes it
    ///     and its digest. Empty when no resource is left.
    /// </summary>
    /// <exception cref="MetadataException">The resources do not parse to their end, so rewriting them would lose the rest.</exception>
    public static byte[] WithIptc(ReadOnlySpan<byte> resources, ReadOnlySpan<byte> block, bool addWhenMissing = true)
    {
        var parsed = Parse(resources);
        var iptc = parsed.FindIndex(r => r.Id == Iptc);
        if (block.IsEmpty)
        {
            parsed.RemoveAll(r => r.Id is Iptc or IptcDigest);
        }
        else
        {
            var resource = new Resource("8BIM"u8.ToArray(), Iptc, [0, 0], block.ToArray());
            if (iptc >= 0)
                parsed[iptc] = resource with { Signature = parsed[iptc].Signature, Name = parsed[iptc].Name };
            else if (addWhenMissing)
                parsed.Add(resource);
            var digest = parsed.FindIndex(r => r.Id == IptcDigest);
            if (digest >= 0)
                parsed[digest] = parsed[digest] with { Data = MD5.HashData(block) };
        }

        using var output = new MemoryStream();
        Span<byte> number = stackalloc byte[4];
        foreach (var resource in parsed)
        {
            output.Write(resource.Signature);
            BinaryPrimitives.WriteUInt16BigEndian(number, resource.Id);
            output.Write(number[..2]);
            output.Write(resource.Name);
            BinaryPrimitives.WriteUInt32BigEndian(number, (uint)resource.Data.Length);
            output.Write(number);
            output.Write(resource.Data);
            if (resource.Data.Length % 2 == 1)
                output.WriteByte(0);
        }

        return output.ToArray();
    }

    // Each resource: a signature ("8BIM", or another program's), a number, a Pascal name padded to an even length, a size,
    // and the data padded to an even length. Zeros after the last are padding.
    private static List<Resource> Parse(ReadOnlySpan<byte> resources)
    {
        var parsed = new List<Resource>();
        var at = 0;
        while (at < resources.Length && resources[at..].ContainsAnyExcept((byte)0))
        {
            if (at + 12 > resources.Length)
                throw Damaged();
            var nameLength = (resources[at + 6] + 2) & ~1;
            var sizeAt = at + 6 + nameLength;
            if (sizeAt + 4 > resources.Length)
                throw Damaged();
            var size = BinaryPrimitives.ReadUInt32BigEndian(resources[sizeAt..]);
            var dataAt = sizeAt + 4;
            if (size > (uint)(resources.Length - dataAt))
                throw Damaged();
            parsed.Add(new Resource(
                resources.Slice(at, 4).ToArray(),
                BinaryPrimitives.ReadUInt16BigEndian(resources[(at + 4)..]),
                resources.Slice(at + 6, nameLength).ToArray(),
                resources.Slice(dataAt, (int)size).ToArray()));
            at = dataAt + (int)size + (int)(size & 1);
        }

        return parsed;
    }

    private static MetadataException Damaged() =>
        new("The Photoshop resources are damaged; rewriting them would lose what follows.", MetadataError.Malformed);

    private sealed record Resource(byte[] Signature, ushort Id, byte[] Name, byte[] Data);
}
