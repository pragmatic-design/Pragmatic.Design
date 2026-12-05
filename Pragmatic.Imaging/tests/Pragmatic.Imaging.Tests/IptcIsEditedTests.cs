using System.Security.Cryptography;
using Pragmatic.Imaging.Codecs.Metadata;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     <see cref="ImageMetadata.EditIptc" /> and its <see cref="IptcEditor" />: values set read back and replace what was
///     there; every other dataset is left as it was; text Windows-1252 cannot hold makes the block UTF-8, declared, with the
///     others still reading the same; the writer's own datasets cannot be set; a damaged block or damaged Photoshop resources
///     are refused rather than lost; the IPTC digest follows the block; and a multi-picture index after the metadata keeps
///     pointing at its images.
/// </summary>
public class IptcIsEditedTests
{
    private static readonly string Files = Path.Combine(AppContext.BaseDirectory, "References", "Iptc");

    [Fact]
    public void Values_set_read_back_and_every_other_dataset_is_left_as_it_was()
    {
        var source = Fixture("IPTC.jpg");
        var before = ImageMetadata.Read(source).Iptc!;

        var edited = ImageMetadata.EditIptc(source, iptc => iptc
            .SetText(5, "A new name")
            .SetTexts(25, ["one", "two", "three"])
            .SetText(90, "Zürich"));

        var after = ImageMetadata.Read(edited).Iptc!;
        after.ObjectName.Should().Be("A new name");
        after.Keywords.Should().Equal("one", "two", "three");
        after.City.Should().Be("Zürich");
        after.IsUtf8.Should().BeFalse("Zürich fits Windows-1252");
        byte[] changed = [5, 25, 90];
        after.DataSets.Where(d => !changed.Contains(d.Number)).Select(Describe)
            .Should().BeEquivalentTo(before.DataSets.Where(d => !changed.Contains(d.Number)).Select(Describe));
    }

    [Fact]
    public void Text_outside_windows_1252_makes_the_block_utf8_and_the_rest_reads_the_same()
    {
        var source = Fixture("Latin.jpg");
        var before = ImageMetadata.Read(source).Iptc!;
        before.IsUtf8.Should().BeFalse();

        var after = ImageMetadata.Read(ImageMetadata.EditIptc(source, iptc => iptc.SetText(5, "写真"))).Iptc!;

        after.IsUtf8.Should().BeTrue();
        after.ObjectName.Should().Be("写真");
        after.City.Should().Be(before.City);
        after.Caption.Should().Be(before.Caption);
    }

    [Fact]
    public void A_block_is_added_to_a_file_without_one_and_removed_when_left_empty()
    {
        var canon = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "References", "Exif", "Canon.jpg"));
        ImageMetadata.Read(canon).Iptc.Should().BeNull();

        var added = ImageMetadata.EditIptc(canon, iptc => iptc.SetText(120, "A caption"));
        var iptc = ImageMetadata.Read(added).Iptc!;
        iptc.Caption.Should().Be("A caption");
        iptc.Find(2, 0)!.Integer.Should().Be(4u, "a new application record is IIM 4");

        var removed = ImageMetadata.EditIptc(added, editor => editor.Remove(2, 120).Should().BeTrue());
        ImageMetadata.Read(removed).Iptc.Should().BeNull();
        removed.Should().Equal(canon);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(1, 90)]
    [InlineData(2, 0)]
    public void The_writers_own_datasets_cannot_be_removed(byte record, byte number)
    {
        Assert.Throws<ArgumentException>(() => new IptcEditor().Remove(record, number));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(202)]
    public void A_binary_dataset_cannot_be_set_as_text(byte number)
    {
        Assert.Throws<ArgumentException>(() => new IptcEditor().SetText(number, "x"));
    }

    [Fact]
    public void A_long_value_is_written_with_an_extended_length()
    {
        var caption = new string('c', 40_000);

        var block = new IptcEditor().SetText(120, caption).ToBlock();

        IptcReader.Read(block).Caption.Should().Be(caption);
        block.AsSpan().IndexOf(new byte[] { 0x1C, 2, 120, 0x80, 0x04 }).Should().BeGreaterThan(0);
    }

    [Fact]
    public void The_iptc_digest_is_the_md5_of_the_new_block()
    {
        var source = Fixture("IPTC.jpg");
        Digest(source).Should().NotBeNull("IPTC.jpg carries Photoshop's IPTC digest");

        var edited = ImageMetadata.EditIptc(source, iptc => iptc.SetText(5, "A new name"));

        Digest(edited).Should().Equal(MD5.HashData(ImageMetadata.Read(edited).Iptc!.Block));
    }

    [Fact]
    public void A_damaged_block_is_refused_rather_than_cut_short()
    {
        byte[] iim = [0x1C, 2, 5, 0, 4, (byte)'n', (byte)'a', (byte)'m', (byte)'e', 0x1C, 2, 120, 0x00, 0x40, (byte)'x'];
        var jpeg = Jpeg(Photoshop(Resource(0x0404, iim)));
        ImageMetadata.Read(jpeg).Iptc!.IsDamaged.Should().BeTrue();

        var exception = Assert.Throws<ImagingException>(() => ImageMetadata.EditIptc(jpeg, iptc => iptc.SetText(5, "x")));

        exception.Reason.Should().Be(ImagingError.InvalidMetadata);
        exception.InnerException.Should().BeOfType<MetadataException>().Which.Reason.Should().Be(MetadataError.Malformed);
    }

    [Fact]
    public void Padding_after_the_last_dataset_is_not_damage()
    {
        byte[] iim = [0x1C, 2, 5, 0, 4, (byte)'n', (byte)'a', (byte)'m', (byte)'e', 0, 0, 0];

        IptcReader.Read(iim).IsDamaged.Should().BeFalse();
    }

    [Fact]
    public void Damaged_photoshop_resources_are_refused_rather_than_lost()
    {
        // A thumbnail resource whose size runs past the end, after which the IPTC one could not be found.
        var resources = Resource(0x040C, new byte[10]);
        resources[11] = 0xFF;
        var jpeg = Jpeg(Photoshop(resources));

        var exception = Assert.Throws<ImagingException>(() => ImageMetadata.EditIptc(jpeg, iptc => iptc.SetText(5, "x")));

        exception.InnerException.Should().BeOfType<MetadataException>().Which.Reason.Should().Be(MetadataError.Malformed);
    }

    [Fact]
    public void Other_photoshop_resources_are_kept()
    {
        var thumbnail = Resource(0x040C, [1, 2, 3, 4, 5]);
        var jpeg = Jpeg(Photoshop([.. thumbnail, .. Resource(0x0404, [0x1C, 2, 5, 0, 1, (byte)'a'])]));

        var edited = ImageMetadata.EditIptc(jpeg, iptc => iptc.SetText(5, "b"));

        edited.AsSpan().IndexOf(thumbnail).Should().BeGreaterThan(0);
        ImageMetadata.Read(edited).Iptc!.ObjectName.Should().Be("b");
    }

    [Fact]
    public void A_png_profile_is_written_and_read_back()
    {
        var png = ImageMetadata.EditIptc(Fixture("IPTC.png"), iptc => iptc.SetText(5, "Written into a PNG"));

        ImageMetadata.Read(png).Iptc!.ObjectName.Should().Be("Written into a PNG");
    }

    [Fact]
    public void The_multi_picture_index_after_the_metadata_still_points_at_its_images()
    {
        var source = MetadataAfterTheIndex.Build();
        var images = Hex(source);
        images.Should().ContainSingle().Which.Should().StartWith("FFD8");

        var iptc = ImageMetadata.EditIptc(source, editor => editor.SetText(120, new string('c', 3000)));
        var xmp = ImageMetadata.EditXmp(source, editor => editor.SetText(XmpNamespaces.Basic, "Label", new string('l', 3000)));

        ImageMetadata.Read(iptc).Iptc!.ObjectName.Should().Be(MetadataAfterTheIndex.ObjectName);
        Hex(iptc).Should().Equal(images);
        Hex(xmp).Should().Equal(images);

        static List<string> Hex(byte[] jpeg) => [.. MetadataAfterTheIndex.Images(jpeg).Select(Convert.ToHexString)];
    }

    [Fact]
    public void A_tiff_is_written_in_its_own_tag()
    {
        var tiff = ImageMetadata.EditIptc(Fixture("ExifTool.tif"), iptc => iptc.SetText(5, "Written into a TIFF"));

        ImageMetadata.Read(tiff).Iptc!.ObjectName.Should().Be("Written into a TIFF");
    }

    private static string Describe(IptcDataSet d) => $"{d.Record}:{d.Number}={Convert.ToHexString(d.Value)}";

    // The data of Photoshop's IPTC digest resource (0x0425), or null.
    private static byte[]? Digest(byte[] jpeg)
    {
        var marker = jpeg.AsSpan().IndexOf("8BIM\u0004%"u8);
        return marker < 0 ? null : jpeg.AsSpan(marker + 12, 16).ToArray();
    }

    private static byte[] Resource(ushort id, byte[] data) =>
        [.. "8BIM"u8, (byte)(id >> 8), (byte)id, 0, 0, 0, 0, (byte)(data.Length >> 8), (byte)data.Length, .. data, .. data.Length % 2 == 1 ? new byte[] { 0 } : []];

    private static byte[] Photoshop(byte[] resources)
    {
        byte[] data = [.. "Photoshop 3.0\0"u8, .. resources];
        return [0xFF, 0xED, (byte)((data.Length + 2) >> 8), (byte)(data.Length + 2), .. data];
    }

    private static byte[] Jpeg(byte[] segment) => [0xFF, 0xD8, .. segment, 0xFF, 0xD9];

    private static byte[] Fixture(string name) => File.ReadAllBytes(Path.Combine(Files, name));
}
