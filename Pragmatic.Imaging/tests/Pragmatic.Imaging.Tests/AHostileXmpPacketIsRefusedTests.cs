using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Pragmatic.Imaging.Codecs.Metadata;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     An XMP packet built to make a parser expand entities, fetch a URL, nest without end or allocate past its bounds is
///     refused with a typed error; a damaged extension is left out and the main packet read. And the containers ExifTool's
///     images do not cover: a PNG's compressed <c>iTXt</c>, a TIFF's tag 700.
/// </summary>
public class AHostileXmpPacketIsRefusedTests
{
    private const string Rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";

    [Fact]
    public void A_packet_declaring_a_dtd_is_refused_without_expanding_it()
    {
        // The billion laughs: ten entities each ten times the one before.
        var entities = string.Join("", Enumerable.Range(1, 9).Select(i => $"<!ENTITY lol{i} \"{string.Concat(Enumerable.Repeat($"&lol{i - 1};", 10))}\">"));
        var packet = $"<?xml version=\"1.0\"?><!DOCTYPE x [<!ENTITY lol0 \"lol\">{entities}]><x:xmpmeta xmlns:x=\"adobe:ns:meta/\">&lol9;</x:xmpmeta>";

        var refused = Assert.Throws<MetadataException>(() => XmpReader.Read(Encoding.UTF8.GetBytes(packet)));

        refused.Reason.Should().Be(MetadataError.Prohibited);
    }

    [Fact]
    public void A_packet_declaring_a_dtd_is_refused_even_when_nothing_uses_it()
    {
        var packet = "<?xml version=\"1.0\"?><!DOCTYPE x [<!ENTITY unused \"u\">]>" + Wrapped("<rdf:Description/>");

        var refused = Assert.Throws<MetadataException>(() => XmpReader.Read(Encoding.UTF8.GetBytes(packet)));

        refused.Reason.Should().Be(MetadataError.Prohibited);
    }

    [Fact]
    public void A_packet_naming_an_external_entity_is_refused()
    {
        const string packet = "<?xml version=\"1.0\"?><!DOCTYPE x [<!ENTITY secret SYSTEM \"file:///etc/passwd\">]><x>&secret;</x>";

        var refused = Assert.Throws<MetadataException>(() => XmpReader.Read(Encoding.UTF8.GetBytes(packet)));

        refused.Reason.Should().Be(MetadataError.Prohibited);
    }

    [Fact]
    public void A_packet_that_is_not_xml_is_refused_when_read_alone()
    {
        var refused = Assert.Throws<MetadataException>(() => XmpReader.Read("<x:xmpmeta>no namespace</x:xmpmeta>"u8));

        refused.Reason.Should().Be(MetadataError.Malformed);
    }

    [Fact]
    public void A_damaged_packet_in_an_image_is_left_out_and_its_exif_still_read()
    {
        var gps = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "References", "Exif", "GPS.jpg"));
        byte[] jpeg = [.. gps[..2], .. Segment([.. "http://ns.adobe.com/xap/1.0/\0<x:xmpmeta>broken"u8]), .. gps[2..]];

        var metadata = ImageMetadata.Read(jpeg);

        metadata.Xmp.Should().BeNull();
        metadata.Exif!.Gps.Should().NotBeNull();
    }

    [Fact]
    public void A_packet_declaring_a_dtd_in_an_image_refuses_the_file()
    {
        var gps = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "References", "Exif", "GPS.jpg"));
        var packet = Encoding.UTF8.GetBytes("<!DOCTYPE x [<!ENTITY a \"b\">]>" + Wrapped("<rdf:Description/>"));
        byte[] jpeg = [.. gps[..2], .. Segment([.. "http://ns.adobe.com/xap/1.0/\0"u8, .. packet]), .. gps[2..]];

        var refused = Assert.Throws<ImagingException>(() => ImageMetadata.Read(jpeg));

        refused.Reason.Should().Be(ImagingError.InvalidMetadata);
        ((MetadataException)refused.InnerException!).Reason.Should().Be(MetadataError.Prohibited);
    }

    [Fact]
    public void Structures_nested_past_the_limit_are_refused()
    {
        var open = string.Concat(Enumerable.Repeat("<t:s rdf:parseType='Resource'>", 40));
        var close = string.Concat(Enumerable.Repeat("</t:s>", 40));

        var refused = Assert.Throws<MetadataException>(() => XmpReader.Read(Packet($"<rdf:Description xmlns:t='urn:t'>{open}{close}</rdf:Description>")));

        refused.Reason.Should().Be(MetadataError.TooDeep);
    }

    [Fact]
    public void Structures_nested_within_the_limit_are_read()
    {
        var open = string.Concat(Enumerable.Repeat("<t:s rdf:parseType='Resource'>", 10));
        var close = string.Concat(Enumerable.Repeat("</t:s>", 10));

        var xmp = XmpReader.Read(Packet($"<rdf:Description xmlns:t='urn:t'>{open}<t:leaf>deep</t:leaf>{close}</rdf:Description>"));

        var property = xmp.Properties.Single();
        for (var level = 1; level < 10; level++)
            property = property.Children.Single();
        property.Field("urn:t", "leaf")!.Value.Should().Be("deep");
    }

    [Fact]
    public void A_packet_over_the_size_limit_is_refused()
    {
        var packet = Packet($"<rdf:Description xmlns:t='urn:t' t:a='{new string('x', 2000)}'/>");

        var refused = Assert.Throws<MetadataException>(() => XmpReader.Read(packet, new MetadataLimits { MaximumXmpBytes = 1000 }));

        refused.Reason.Should().Be(MetadataError.TooLarge);
    }

    [Fact]
    public void An_extension_declaring_more_than_the_limit_is_refused()
    {
        var jpeg = WithExtension(declaredLength: 100_000_000, parts: [(0, "<x/>"u8.ToArray())]);

        var refused = Assert.Throws<ImagingException>(() => ImageMetadata.Read(jpeg));

        refused.Reason.Should().Be(ImagingError.InvalidMetadata);
        ((MetadataException)refused.InnerException!).Reason.Should().Be(MetadataError.TooLarge);
    }

    [Fact]
    public void An_extension_with_a_gap_is_left_out_and_the_main_packet_read()
    {
        var extension = Encoding.UTF8.GetBytes(Wrapped("<rdf:Description xmlns:t='urn:t' t:extra='x'/>"));
        // The first half is there, the second never comes.
        var jpeg = WithExtension(extension.Length, [(0, extension[..(extension.Length / 2)])]);

        var xmp = ImageMetadata.Read(jpeg).Xmp!;

        xmp.HasExtendedPacket.Should().BeFalse();
        xmp.Find("urn:t", "main")!.Value.Should().Be("y");
        xmp.Find("urn:t", "extra").Should().BeNull();
    }

    [Fact]
    public void An_extension_in_two_parts_is_reassembled()
    {
        var extension = Encoding.UTF8.GetBytes(Wrapped("<rdf:Description xmlns:t='urn:t' t:extra='x'/>"));
        var half = extension.Length / 2;
        // In reverse order: each part says where it goes.
        var jpeg = WithExtension(extension.Length, [(half, extension[half..]), (0, extension[..half])]);

        var xmp = ImageMetadata.Read(jpeg).Xmp!;

        xmp.ExtendedPacket.ToArray().Should().Equal(extension);
        xmp.Find("urn:t", "extra")!.Value.Should().Be("x");
    }

    [Fact]
    public void A_pngs_compressed_itxt_packet_is_read()
    {
        var png = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "References", "Xmp", "PNG.png"));
        var original = ImageMetadata.Read(png).Xmp!;
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(original.Packet);
        byte[] data = [.. "XML:com.adobe.xmp\0"u8, 1, 0, 0, 0, .. compressed.ToArray()];
        var withCompressed = ReplaceItxt(png, data);

        var xmp = ImageMetadata.Read(withCompressed).Xmp!;

        xmp.Packet.ToArray().Should().Equal(original.Packet.ToArray());
        xmp.Title.Should().Be(original.Title);
    }

    [Fact]
    public void A_compressed_itxt_packet_inflating_past_the_limit_is_refused()
    {
        var png = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "References", "Xmp", "PNG.png"));
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(new byte[10_000_000]);
        byte[] data = [.. "XML:com.adobe.xmp\0"u8, 1, 0, 0, 0, .. compressed.ToArray()];

        var refused = Assert.Throws<ImagingException>(() => ImageMetadata.Read(ReplaceItxt(png, data), limits: new MetadataLimits { MaximumXmpBytes = 1_000_000 }));

        ((MetadataException)refused.InnerException!).Reason.Should().Be(MetadataError.TooLarge);
    }

    [Fact]
    public void A_tiffs_tag_700_packet_is_read()
    {
        var packet = Packet("<rdf:Description xmlns:dc='http://purl.org/dc/elements/1.1/'><dc:title><rdf:Alt><rdf:li xml:lang='x-default'>In a TIFF</rdf:li></rdf:Alt></dc:title></rdf:Description>");
        // A big-endian TIFF whose IFD0 holds one entry: tag 700, Byte, the packet after the directory.
        var tiff = new byte[8 + 2 + 12 + 4 + packet.Length];
        "MM\0*"u8.CopyTo(tiff);
        BinaryPrimitives.WriteUInt32BigEndian(tiff.AsSpan(4), 8);
        BinaryPrimitives.WriteUInt16BigEndian(tiff.AsSpan(8), 1);
        BinaryPrimitives.WriteUInt16BigEndian(tiff.AsSpan(10), 0x02BC);
        BinaryPrimitives.WriteUInt16BigEndian(tiff.AsSpan(12), 1);
        BinaryPrimitives.WriteUInt32BigEndian(tiff.AsSpan(14), (uint)packet.Length);
        BinaryPrimitives.WriteUInt32BigEndian(tiff.AsSpan(18), 26);
        packet.CopyTo(tiff, 26);

        var xmp = XmpReader.FromImage(tiff)!;

        xmp.Title.Should().Be("In a TIFF");
    }

    private static string Wrapped(string descriptions) =>
        $"<x:xmpmeta xmlns:x='adobe:ns:meta/'><rdf:RDF xmlns:rdf='{Rdf}'>{descriptions}</rdf:RDF></x:xmpmeta>";

    private static byte[] Packet(string descriptions) => Encoding.UTF8.GetBytes(Wrapped(descriptions));

    // A JPEG (SOI, segments, EOI) whose main packet names the extension's GUID, and the extension's parts.
    private static byte[] WithExtension(int declaredLength, (int Offset, byte[] Data)[] parts)
    {
        const string guid = "0123456789ABCDEF0123456789ABCDEF";
        var main = Encoding.UTF8.GetBytes(Wrapped($"<rdf:Description xmlns:t='urn:t' xmlns:xmpNote='http://ns.adobe.com/xmp/note/' t:main='y' xmpNote:HasExtendedXMP='{guid}'/>"));
        var jpeg = new List<byte> { 0xFF, 0xD8 };
        jpeg.AddRange(Segment([.. "http://ns.adobe.com/xap/1.0/\0"u8, .. main]));
        foreach (var (offset, data) in parts)
        {
            var header = new byte[8];
            BinaryPrimitives.WriteUInt32BigEndian(header, (uint)declaredLength);
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), (uint)offset);
            jpeg.AddRange(Segment([.. "http://ns.adobe.com/xmp/extension/\0"u8, .. Encoding.ASCII.GetBytes(guid), .. header, .. data]));
        }

        jpeg.AddRange([0xFF, 0xD9]);
        return [.. jpeg];
    }

    private static byte[] Segment(byte[] data)
    {
        var segment = new byte[4 + data.Length];
        segment[0] = 0xFF;
        segment[1] = 0xE1;
        BinaryPrimitives.WriteUInt16BigEndian(segment.AsSpan(2), (ushort)(2 + data.Length));
        data.CopyTo(segment, 4);
        return segment;
    }

    // The PNG with its iTXt chunk's data replaced; the CRC is left as it was, which nothing on this path checks.
    private static byte[] ReplaceItxt(byte[] png, byte[] data)
    {
        var output = new List<byte>(png[..8]);
        for (var at = 8; at < png.Length;)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at));
            if (png.AsSpan(at + 4, 4).SequenceEqual("iTXt"u8))
            {
                var size = new byte[4];
                BinaryPrimitives.WriteInt32BigEndian(size, data.Length);
                output.AddRange([.. size, .. "iTXt"u8, .. data, .. png.AsSpan(at + 8 + length, 4)]);
            }
            else
            {
                output.AddRange(png.AsSpan(at, 12 + length));
            }

            at += 12 + length;
        }

        return [.. output];
    }
}
