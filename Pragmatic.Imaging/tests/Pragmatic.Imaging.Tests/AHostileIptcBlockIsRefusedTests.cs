using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Pragmatic.Imaging.Codecs.Metadata;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     IPTC-IIM from an untrusted file: a block, a dataset's declared length, a PNG profile's or the Photoshop resources' size
///     over <see cref="MetadataLimits" />, or too many datasets, is refused with the metadata error; a block that is merely
///     damaged is read as far as it goes. And the character set: Windows-1252 without a declaration, UTF-8 with one.
/// </summary>
public class AHostileIptcBlockIsRefusedTests
{
    [Fact]
    public void An_extended_dataset_declaring_more_than_the_limit_is_refused()
    {
        // 0x8004: the length is the next four bytes, here 100 MB.
        byte[] block = [0x1C, 2, 202, 0x80, 0x04, .. BigEndian(100_000_000)];

        AssertRefused(() => IptcReader.Read(block), MetadataError.TooLarge);
    }

    [Fact]
    public void A_block_over_the_limit_is_refused()
    {
        var block = DataSets(Enumerable.Repeat(((byte)2, (byte)25, "keyword"), 20));

        AssertRefused(() => IptcReader.Read(block, new MetadataLimits { MaximumIptcBytes = 100 }), MetadataError.TooLarge);
    }

    [Fact]
    public void More_datasets_than_the_limit_are_refused()
    {
        var block = DataSets(Enumerable.Repeat(((byte)2, (byte)25, "keyword"), 10));

        AssertRefused(() => IptcReader.Read(block, new MetadataLimits { MaximumIptcDataSets = 9 }), MetadataError.TooManyEntries);
        IptcReader.Read(block, new MetadataLimits { MaximumIptcDataSets = 10 }).Keywords.Should().HaveCount(10);
    }

    [Fact]
    public void A_dataset_running_past_the_end_ends_the_block_and_what_came_before_is_read()
    {
        byte[] block = [.. DataSets([(2, 5, "title")]), 0x1C, 2, 120, 0x00, 0x40, .. "short"u8];

        var iptc = IptcReader.Read(block);

        iptc.ObjectName.Should().Be("title");
        iptc.DataSets.Should().ContainSingle();
    }

    [Fact]
    public void A_byte_other_than_the_tag_marker_ends_the_block()
    {
        byte[] block = [.. DataSets([(2, 5, "title")]), 0x00, .. DataSets([(2, 120, "caption")])];

        var iptc = IptcReader.Read(block);

        iptc.ObjectName.Should().Be("title");
        iptc.Caption.Should().BeNull();
    }

    [Fact]
    public void A_resource_split_across_app13_segments_is_read_whole()
    {
        var resources = Resource(DataSets([(2, 5, "split title"), (2, 120, "split caption")]));
        var half = resources.Length / 2;

        var jpeg = Jpeg(Photoshop(resources[..half]), Photoshop(resources[half..]));

        var iptc = ImageMetadata.Read(jpeg).Iptc!;
        iptc.ObjectName.Should().Be("split title");
        iptc.Caption.Should().Be("split caption");
    }

    [Fact]
    public void Photoshop_resources_over_the_limit_are_refused()
    {
        var segment = Photoshop(new byte[60_000]);
        var jpeg = Jpeg(segment, segment, segment);

        var exception = Assert.Throws<ImagingException>(() => ImageMetadata.Read(jpeg, limits: new MetadataLimits { MaximumIptcBytes = 100_000 }));

        exception.Reason.Should().Be(ImagingError.InvalidMetadata);
        exception.InnerException.Should().BeOfType<MetadataException>().Which.Reason.Should().Be(MetadataError.TooLarge);
    }

    [Fact]
    public void A_resource_running_past_the_end_is_damaged_and_gives_no_iptc()
    {
        var resource = Resource(DataSets([(2, 5, "title")]));
        BinaryPrimitives.WriteUInt32BigEndian(resource.AsSpan(8), 10_000);

        ImageMetadata.Read(Jpeg(Photoshop(resource))).Iptc.Should().BeNull();
    }

    [Fact]
    public void A_png_profile_declaring_more_than_the_limit_is_refused()
    {
        var text = Encoding.ASCII.GetBytes("\nIPTC profile\n 100000000\n1c0205\n");
        byte[] chunk = [.. "Raw profile type iptc\0"u8, 0, .. Deflate(text)];
        var png = Png(chunk);

        var exception = Assert.Throws<ImagingException>(() => ImageMetadata.Read(png));

        exception.InnerException.Should().BeOfType<MetadataException>().Which.Reason.Should().Be(MetadataError.TooLarge);
    }

    [Fact]
    public void Text_is_windows_1252_without_a_declaration_and_utf8_with_one()
    {
        byte[] euro = [0x1C, 2, 120, 0, 1, 0x80];
        IptcReader.Read(euro).Caption.Should().Be("€");

        byte[] utf8 = [0x1C, 1, 90, 0, 3, 0x1B, 0x25, 0x47, 0x1C, 2, 120, 0, 3, 0xE2, 0x82, 0xAC];
        var iptc = IptcReader.Read(utf8);
        iptc.IsUtf8.Should().BeTrue();
        iptc.Caption.Should().Be("€");
    }

    private static void AssertRefused(Action act, MetadataError reason)
    {
        var exception = Assert.Throws<MetadataException>(act);
        exception.Reason.Should().Be(reason);
    }

    private static byte[] BigEndian(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        return bytes;
    }

    private static byte[] DataSets(IEnumerable<(byte Record, byte Number, string Text)> dataSets)
    {
        var block = new List<byte>();
        foreach (var (record, number, text) in dataSets)
        {
            var value = Encoding.ASCII.GetBytes(text);
            block.AddRange([0x1C, record, number, (byte)(value.Length >> 8), (byte)value.Length]);
            block.AddRange(value);
        }

        return [.. block];
    }

    // One "8BIM" resource 0x0404 with an empty name: signature, number, name (length 0, padded), size, data.
    private static byte[] Resource(byte[] data) =>
        [.. "8BIM"u8, 0x04, 0x04, 0, 0, .. BigEndian((uint)data.Length), .. data, .. data.Length % 2 == 1 ? new byte[] { 0 } : []];

    private static byte[] Photoshop(byte[] resources)
    {
        byte[] data = [.. "Photoshop 3.0\0"u8, .. resources];
        return [0xFF, 0xED, (byte)((data.Length + 2) >> 8), (byte)(data.Length + 2), .. data];
    }

    private static byte[] Jpeg(params byte[][] segments) => [0xFF, 0xD8, .. segments.SelectMany(s => s), 0xFF, 0xD9];

    // A 1×1 grey PNG with the chunk as a zTXt before its image data; CRCs are not checked on this path.
    private static byte[] Png(byte[] zTxt)
    {
        var png = new List<byte>([0x89, .. "PNG\r\n\u001A\n"u8]);
        Chunk(png, "IHDR", [0, 0, 0, 1, 0, 0, 0, 1, 8, 0, 0, 0, 0]);
        Chunk(png, "zTXt", zTxt);
        Chunk(png, "IDAT", Deflate([0, 0]));
        Chunk(png, "IEND", []);
        return [.. png];

        static void Chunk(List<byte> png, string type, byte[] data)
        {
            png.AddRange(BigEndian((uint)data.Length));
            png.AddRange(Encoding.ASCII.GetBytes(type));
            png.AddRange(data);
            png.AddRange(new byte[4]);
        }
    }

    private static byte[] Deflate(byte[] data)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal))
            zlib.Write(data);
        return output.ToArray();
    }
}
