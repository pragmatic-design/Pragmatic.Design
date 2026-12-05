using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Pragmatic.Imaging.Codecs.Metadata;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     <see cref="ImageMetadata.EditXmp" />, its <see cref="XmpEditor" />, and <see cref="ImageMetadata.RemoveGps" /> on XMP:
///     a value set reads back as set and replaces what was there in either RDF form; every other property is left as it was;
///     a language alternative keeps its other languages; a namespace needs a prefix; a position is removed at any depth and
///     from a JPEG's extended packet, whose GUID follows; and a packet that cannot be read is refused, not overwritten.
/// </summary>
public class XmpIsEditedTests
{
    private const string Example = "http://example.com/ns/";

    private static readonly string Files = Path.Combine(AppContext.BaseDirectory, "References", "Xmp");

    [Fact]
    public void Values_set_read_back_and_every_other_property_is_left_as_it_was()
    {
        var source = Fixture("XMP.jpg");
        var before = ImageMetadata.Read(source).Xmp!;

        var edited = ImageMetadata.EditXmp(source, xmp => xmp
            .SetText(XmpNamespaces.Photoshop, "Headline", "A new headline")
            .SetAlternative(XmpNamespaces.DublinCore, "title", "A new title")
            .SetBag(XmpNamespaces.DublinCore, "subject", ["one", "two"])
            .SetSeq(XmpNamespaces.DublinCore, "creator", ["Ada Lovelace"]));

        var after = ImageMetadata.Read(edited).Xmp!;
        after.Headline.Should().Be("A new headline");
        after.Title.Should().Be("A new title");
        after.Keywords.Should().Equal("one", "two");
        after.Creators.Should().Equal("Ada Lovelace");
        after.Properties.Count(p => p.Namespace == XmpNamespaces.Photoshop && p.Name == "Headline").Should().Be(1);

        string[] changed = ["Headline", "title", "subject", "creator"];
        var untouched = before.Properties.Where(p => !changed.Contains(p.Name)).Select(Describe).ToList();
        after.Properties.Where(p => !changed.Contains(p.Name)).Select(Describe).Should().Equal(untouched);
    }

    [Fact]
    public void Removing_a_property_takes_it_out_whether_written_as_an_attribute_or_an_element()
    {
        var google = Fixture("Google.jpg");
        var attributeForm = ImageMetadata.Read(google).Xmp!.Find(XmpNamespaces.Note, "HasExtendedXMP");
        attributeForm.Should().NotBeNull();

        var removed = new List<bool>();
        var edited = ImageMetadata.EditXmp(google, xmp =>
        {
            removed.Add(xmp.Remove(XmpNamespaces.Note, "HasExtendedXMP"));
            removed.Add(xmp.Remove(XmpNamespaces.Note, "HasExtendedXMP"));
        });
        removed.Should().Equal(true, false);
        ImageMetadata.Read(edited).Xmp!.Find(XmpNamespaces.Note, "HasExtendedXMP").Should().BeNull();

        var element = ImageMetadata.EditXmp(Fixture("XMP.jpg"), xmp => xmp.Remove(XmpNamespaces.DublinCore, "rights").Should().BeTrue());
        ImageMetadata.Read(element).Xmp!.Rights.Should().BeNull();
    }

    [Fact]
    public void A_language_alternative_keeps_its_other_languages_with_the_default_first()
    {
        var packet = new XmpEditor()
            .SetAlternative(XmpNamespaces.DublinCore, "title", "Ciao", "it-IT")
            .SetAlternative(XmpNamespaces.DublinCore, "title", "Hello")
            .SetAlternative(XmpNamespaces.DublinCore, "title", "Hi")
            .ToPacket();

        var title = XmpReader.Read(packet).Find(XmpNamespaces.DublinCore, "title")!;
        title.Kind.Should().Be(XmpPropertyKind.Alt);
        title.Children.Select(c => (c.Language, c.Value)).Should().Equal(("x-default", "Hi"), ("it-IT", "Ciao"));
    }

    [Fact]
    public void A_namespace_the_packet_does_not_know_needs_a_prefix()
    {
        Assert.Throws<ArgumentException>(() => new XmpEditor().SetText(Example, "Thing", "x"));

        var packet = new XmpEditor().DeclareNamespace("ex", Example).SetText(Example, "Thing", "x").ToPacket();

        var thing = XmpReader.Read(packet).Find(Example, "Thing")!;
        thing.Prefix.Should().Be("ex");
        thing.Text.Should().Be("x");
    }

    [Fact]
    public void A_new_packet_is_wrapped_and_added_to_a_file_without_one()
    {
        var packet = Encoding.UTF8.GetString(new XmpEditor().SetText(XmpNamespaces.Basic, "Label", "Red").ToPacket());
        packet.Should().StartWith($"<?xpacket begin=\"{(char)0xFEFF}\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?>");
        packet.Should().EndWith("<?xpacket end=\"w\"?>");

        var canon = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "References", "Exif", "Canon.jpg"));
        ImageMetadata.Read(canon).Xmp.Should().BeNull();
        var edited = ImageMetadata.EditXmp(canon, xmp => xmp.SetText(XmpNamespaces.Basic, "Label", "Red"));

        var read = ImageMetadata.Read(edited);
        read.Xmp!.Label.Should().Be("Red");
        read.Exif!.Entries.Count.Should().Be(ImageMetadata.Read(canon).Exif!.Entries.Count);
    }

    [Theory]
    [InlineData("XmpGps.jpg")]
    [InlineData("XmpGps.png")]
    public void RemoveGps_reaches_every_position_in_the_xmp_and_the_exif(string file)
    {
        var source = Fixture(file);
        var before = ImageMetadata.Read(source);
        before.Exif!.Gps.Should().NotBeNull();
        Gps(before.Xmp!.Properties).Should().NotBeEmpty();

        var after = ImageMetadata.Read(ImageMetadata.RemoveGps(source));

        after.Exif!.Gps.Should().BeNull();
        Gps(after.Xmp!.Properties).Should().BeEmpty();
        after.Xmp.Properties.Count.Should().Be(before.Xmp.Properties.Count(p => !IsGps(p)));
    }

    [Fact]
    public void RemoveGps_keeps_a_structure_without_its_position_fields()
    {
        var after = ImageMetadata.Read(ImageMetadata.RemoveGps(Fixture("XmpGps.jpg"))).Xmp!;

        var location = after.Properties.Single(p => p.Name == "LocationCreated");
        location.Children.Should().ContainSingle();
        location.Children[0].Children.Select(f => (f.Name, f.Value)).Should().Equal(("City", "Milano"));
    }

    [Fact]
    public void RemoveGps_leaves_a_file_without_a_position_unchanged()
    {
        var source = Fixture("XMP.jpg");

        ImageMetadata.RemoveGps(source).Should().Equal(source);
    }

    [Fact]
    public void RemoveGps_rewrites_the_extended_packet_under_its_new_guid()
    {
        var source = ExtendedXmpWithAPosition.Build();
        var before = ImageMetadata.Read(source).Xmp!;
        before.HasExtendedPacket.Should().BeTrue();
        Gps(before.Properties).Should().ContainSingle().Which.Value.Should().Be(ExtendedXmpWithAPosition.Latitude);

        var after = ImageMetadata.Read(ImageMetadata.RemoveGps(source)).Xmp!;

        after.HasExtendedPacket.Should().BeTrue();
        Gps(after.Properties).Should().BeEmpty();
        after.Properties.Count.Should().Be(before.Properties.Count - 1);
        after.Find(XmpNamespaces.Note, "HasExtendedXMP")!.Text.Should().Be(Convert.ToHexString(MD5.HashData(after.ExtendedPacket)));
    }

    [Fact]
    public void A_damaged_extension_is_refused_by_RemoveGps_and_left_alone_by_an_edit()
    {
        // Each part declares one byte more than the parts cover: a gap, so the extension is left out when reading.
        var damaged = ExtendedXmpWithAPosition.Build();
        var header = "http://ns.adobe.com/xmp/extension/\0"u8;
        for (var at = damaged.AsSpan().IndexOf(header); at >= 0;)
        {
            var length = damaged.AsSpan(at + header.Length + 32, 4);
            BinaryPrimitives.WriteUInt32BigEndian(length, BinaryPrimitives.ReadUInt32BigEndian(length) + 1);
            var next = damaged.AsSpan(at + 1).IndexOf(header);
            at = next < 0 ? -1 : at + 1 + next;
        }

        ImageMetadata.Read(damaged).Xmp!.HasExtendedPacket.Should().BeFalse();

        AssertRefused(() => ImageMetadata.RemoveGps(damaged), MetadataError.Malformed);
        var edited = ImageMetadata.EditXmp(damaged, xmp => xmp.SetText(XmpNamespaces.Basic, "Label", "Red"));
        ImageMetadata.Read(edited).Xmp!.Label.Should().Be("Red");
        edited.AsSpan().IndexOf(header).Should().BeGreaterThan(0);
    }

    [Fact]
    public void An_extension_left_alone_is_copied_as_it_was()
    {
        var source = Fixture("Google.jpg");
        var before = ImageMetadata.Read(source).Xmp!;

        var after = ImageMetadata.Read(ImageMetadata.EditXmp(source, xmp => xmp.SetText(XmpNamespaces.Basic, "Label", "Red"))).Xmp!;

        after.Label.Should().Be("Red");
        after.ExtendedPacket.ToArray().Should().Equal(before.ExtendedPacket.ToArray());
    }

    [Fact]
    public void A_packet_that_is_not_xml_is_refused_rather_than_overwritten()
    {
        var damaged = JpegWith("<x:xmpmeta xmlns:x='adobe:ns:meta/'><rdf:RDF"u8.ToArray());
        ImageMetadata.Read(damaged).Xmp.Should().BeNull();

        AssertRefused(() => ImageMetadata.EditXmp(damaged, xmp => xmp.SetText(XmpNamespaces.Basic, "Label", "Red")), MetadataError.Malformed);
        AssertRefused(() => ImageMetadata.RemoveGps(damaged), MetadataError.Malformed);
    }

    [Fact]
    public void A_dtd_is_refused_when_editing_as_when_reading()
    {
        var hostile = JpegWith("<!DOCTYPE x [<!ENTITY a 'a'>]><x:xmpmeta xmlns:x='adobe:ns:meta/'/>"u8.ToArray());

        AssertRefused(() => ImageMetadata.EditXmp(hostile, _ => { }), MetadataError.Prohibited);
    }

    [Fact]
    public void A_packet_too_large_for_a_jpeg_segment_is_refused_and_a_png_takes_it()
    {
        var large = new string('x', 70_000);

        AssertRefused(() => ImageMetadata.EditXmp(Fixture("XMP.jpg"), xmp => xmp.SetText(XmpNamespaces.Basic, "Label", large)), MetadataError.TooLarge);
        var png = ImageMetadata.EditXmp(Fixture("PNG.png"), xmp => xmp.SetText(XmpNamespaces.Basic, "Label", large));
        ImageMetadata.Read(png).Xmp!.Label.Should().Be(large);
    }

    [Fact]
    public void A_tiff_is_written_in_its_own_tag_a_packet_too_large_for_a_jpeg_segment_included()
    {
        var tiff = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "References", "Exif", "ExifTool.tif"));
        var large = new string('x', 70_000);

        var written = ImageMetadata.EditXmp(tiff, xmp => xmp.SetText(XmpNamespaces.Basic, "Label", large));

        ImageMetadata.Read(written).Xmp!.Label.Should().Be(large);
    }

    private static void AssertRefused(Func<byte[]> act, MetadataError reason)
    {
        var exception = Assert.Throws<ImagingException>(() => act());
        exception.Reason.Should().Be(ImagingError.InvalidMetadata);
        exception.InnerException.Should().BeOfType<MetadataException>().Which.Reason.Should().Be(reason);
    }

    private static List<XmpProperty> Gps(IEnumerable<XmpProperty> properties) =>
        properties.SelectMany(p => IsGps(p) ? [p] : Gps(p.Children)).ToList();

    private static bool IsGps(XmpProperty property) => property.Name.StartsWith("GPS", StringComparison.OrdinalIgnoreCase);

    private static string Describe(XmpProperty p) =>
        $"{p.Namespace}{p.Prefix}:{p.Name}/{p.Kind}/{p.Language}={p.Value}[{string.Join(",", p.Children.Select(Describe))}]";

    // A JPEG holding only the packet: SOI, the APP1 segment, EOI.
    private static byte[] JpegWith(byte[] packet)
    {
        byte[] data = [.. "http://ns.adobe.com/xap/1.0/\0"u8, .. packet];
        return [0xFF, 0xD8, 0xFF, 0xE1, (byte)((data.Length + 2) >> 8), (byte)(data.Length + 2), .. data, 0xFF, 0xD9];
    }

    private static byte[] Fixture(string name) => File.ReadAllBytes(Path.Combine(Files, name));
}
