using System.Buffers.Binary;
using System.Text;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     Pillow's multi-picture file (References/Iptc/Mpo.jpg) with an IPTC block and an XMP packet put after its index, by
///     hand and without the writers under test, the index's offsets moved by the bytes inserted. Writers place metadata
///     before the index; a file arranged otherwise, as ExifTool.jpg's APP13 is, is what the index correction exists for.
///     And an independent reading of where the index says each image is.
/// </summary>
internal static class MetadataAfterTheIndex
{
    public const string ObjectName = "Two pictures";

    public static byte[] Build()
    {
        var mpo = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "References", "Iptc", "Mpo.jpg"));
        var (header, end) = Index(mpo);

        byte[] iim = [0x1C, 2, 0, 0, 2, 0, 4, 0x1C, 2, 5, 0, (byte)ObjectName.Length, .. Encoding.ASCII.GetBytes(ObjectName)];
        byte[] resource = [.. "8BIM"u8, 0x04, 0x04, 0, 0, 0, 0, 0, (byte)iim.Length, .. iim, .. iim.Length % 2 == 1 ? new byte[] { 0 } : []];
        var app13 = Segment(0xED, [.. "Photoshop 3.0\0"u8, .. resource]);
        var xmp = Segment(0xE1, [.. "http://ns.adobe.com/xap/1.0/\0"u8, .. Encoding.UTF8.GetBytes(
            "<x:xmpmeta xmlns:x='adobe:ns:meta/'><rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'>"
            + "<rdf:Description rdf:about='' xmlns:dc='http://purl.org/dc/elements/1.1/'/></rdf:RDF></x:xmpmeta>")]);

        byte[] built = [.. mpo[..end], .. app13, .. xmp, .. mpo[end..]];
        // The index's header did not move; the images after the first moved by what was inserted.
        foreach (var at in OffsetFields(built, header))
        {
            var value = Read32(built, at, BigEndian(built, header));
            if (value != 0)
                Write32(built, at, value + (uint)(app13.Length + xmp.Length), BigEndian(built, header));
        }

        return built;
    }

    /// <summary>Each image after the first, as the index places it: its bytes, which must start a JPEG.</summary>
    public static List<byte[]> Images(byte[] jpeg)
    {
        var (header, _) = Index(jpeg);
        var bigEndian = BigEndian(jpeg, header);
        var images = new List<byte[]>();
        foreach (var at in OffsetFields(jpeg, header))
        {
            var offset = Read32(jpeg, at, bigEndian);
            if (offset == 0)
                continue;
            var size = Read32(jpeg, at - 4, bigEndian);
            images.Add(jpeg.AsSpan((int)(header + offset), (int)size).ToArray());
        }

        return images;
    }

    // The index's TIFF header, and where its APP2 segment ends.
    private static (int Header, int End) Index(byte[] jpeg)
    {
        for (var at = 2; jpeg[at + 1] != 0xDA;)
        {
            var length = 2 + BinaryPrimitives.ReadUInt16BigEndian(jpeg.AsSpan(at + 2));
            if (jpeg[at + 1] == 0xE2 && jpeg.AsSpan(at + 4).StartsWith("MPF\0"u8))
                return (at + 8, at + length);
            at += length;
        }

        throw new InvalidOperationException("No multi-picture index.");
    }

    // Where each MP entry's offset field lies: tag 0xB002 lists 16-byte entries, the offset 8 bytes in.
    private static IEnumerable<int> OffsetFields(byte[] jpeg, int header)
    {
        var bigEndian = BigEndian(jpeg, header);
        var ifd = header + (int)Read32(jpeg, header + 4, bigEndian);
        var count = bigEndian ? BinaryPrimitives.ReadUInt16BigEndian(jpeg.AsSpan(ifd)) : BinaryPrimitives.ReadUInt16LittleEndian(jpeg.AsSpan(ifd));
        for (var i = 0; i < count; i++)
        {
            var entry = ifd + 2 + 12 * i;
            var tag = bigEndian ? BinaryPrimitives.ReadUInt16BigEndian(jpeg.AsSpan(entry)) : BinaryPrimitives.ReadUInt16LittleEndian(jpeg.AsSpan(entry));
            if (tag != 0xB002)
                continue;
            var length = (int)Read32(jpeg, entry + 4, bigEndian);
            var values = header + (int)Read32(jpeg, entry + 8, bigEndian);
            for (var image = 0; image < length / 16; image++)
                yield return values + 16 * image + 8;
        }
    }

    private static bool BigEndian(byte[] jpeg, int header) => jpeg[header] == (byte)'M';

    private static uint Read32(byte[] data, int at, bool bigEndian) =>
        bigEndian ? BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(at)) : BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at));

    private static void Write32(byte[] data, int at, uint value, bool bigEndian)
    {
        if (bigEndian)
            BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(at), value);
        else
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(at), value);
    }

    private static byte[] Segment(byte marker, byte[] data) =>
        [0xFF, marker, (byte)((data.Length + 2) >> 8), (byte)(data.Length + 2), .. data];
}
