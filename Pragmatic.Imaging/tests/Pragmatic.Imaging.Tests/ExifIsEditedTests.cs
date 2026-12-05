using Pragmatic.Imaging.Codecs.Metadata;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     <see cref="ImageMetadata.EditExif" /> and its <see cref="ExifEditor" />: a value set reads back as set, in the source's
///     byte order; setting a tag replaces it; the structure the writer owns cannot be set by hand; an editor left empty
///     removes the block; and a block too large for a JPEG segment, or one that loops, is refused with the metadata error.
/// </summary>
public class ExifIsEditedTests
{
    private static readonly string Files = Path.Combine(AppContext.BaseDirectory, "References", "Exif");

    [Theory]
    [InlineData("Canon.jpg")] // little-endian
    [InlineData("Nikon.jpg")] // big-endian
    public void Values_set_read_back_in_the_sources_byte_order(string file)
    {
        var source = File.ReadAllBytes(Path.Combine(Files, file));
        var bigEndian = ImageMetadata.Read(source).Exif!.BigEndian;

        var edited = ImageMetadata.EditExif(source, exif => exif
            .SetText(ExifIfd.Image, ExifTags.Artist, "Grace Hopper")
            .SetShort(ExifIfd.Image, ExifTags.Orientation, 8)
            .SetRational(ExifIfd.Exif, ExifTags.FNumber, (28u, 10u))
            .SetLong(ExifIfd.Exif, 0xA002, 4000)
            .SetText(ExifIfd.Gps, 0x0001, "N"));

        var exif = ImageMetadata.Read(edited).Exif!;
        exif.BigEndian.Should().Be(bigEndian);
        exif.Artist.Should().Be("Grace Hopper");
        exif.Orientation.Should().Be(8);
        exif.FNumber.Should().Be(2.8);
        exif.Find(ExifIfd.Exif, 0xA002)!.First.Should().Be(4000);
        exif.Find(ExifIfd.Gps, 0x0001)!.Text.Should().Be("N");
    }

    [Fact]
    public void Setting_a_tag_replaces_it_and_removing_one_takes_it_out()
    {
        var source = File.ReadAllBytes(Path.Combine(Files, "Canon.jpg"));
        var before = ImageMetadata.Read(source).Exif!;

        var edited = ImageMetadata.EditExif(source, exif =>
        {
            exif.SetText(ExifIfd.Image, ExifTags.Model, "Replaced");
            exif.Remove(ExifIfd.Exif, ExifTags.ExposureTime).Should().BeTrue();
        });

        var after = ImageMetadata.Read(edited).Exif!;
        after.Model.Should().Be("Replaced");
        after.Entries.Count(e => e.Ifd == ExifIfd.Image && e.Tag == ExifTags.Model).Should().Be(1);
        after.ExposureTime.Should().BeNull();
        after.Entries.Count.Should().Be(before.Entries.Count - 1);
    }

    [Fact]
    public void Removing_the_exif_directory_takes_the_interoperability_one_with_it()
    {
        var source = File.ReadAllBytes(Path.Combine(Files, "Canon.jpg"));
        ImageMetadata.Read(source).Exif!.Entries.Should().Contain(e => e.Ifd == ExifIfd.Interoperability);

        var edited = ImageMetadata.EditExif(source, exif => exif.RemoveDirectory(ExifIfd.Exif));

        ImageMetadata.Read(edited).Exif!.Entries.Should().NotContain(e => e.Ifd == ExifIfd.Exif || e.Ifd == ExifIfd.Interoperability);
    }

    [Theory]
    [InlineData(ExifIfd.Image, 0x8769)]
    [InlineData(ExifIfd.Image, 0x8825)]
    [InlineData(ExifIfd.Exif, 0xA005)]
    [InlineData(ExifIfd.Thumbnail, 0x0201)]
    [InlineData(ExifIfd.Thumbnail, 0x0202)]
    public void The_structure_the_writer_owns_cannot_be_set(ExifIfd ifd, ushort tag)
    {
        Assert.Throws<ArgumentException>(() => new ExifEditor().SetLong(ifd, tag, 8));
    }

    [Fact]
    public void An_editor_left_empty_removes_the_block()
    {
        var source = File.ReadAllBytes(Path.Combine(Files, "GPS.jpg"));

        var edited = ImageMetadata.EditExif(source, exif =>
        {
            foreach (var ifd in Enum.GetValues<ExifIfd>())
                exif.RemoveDirectory(ifd);
        });

        ImageMetadata.Read(edited).Exif.Should().BeNull();
    }

    [Fact]
    public void A_file_without_exif_gets_a_block_holding_what_was_set()
    {
        var source = ImageMetadata.EditExif(File.ReadAllBytes(Path.Combine(Files, "GPS.png")), exif =>
        {
            foreach (var ifd in Enum.GetValues<ExifIfd>())
                exif.RemoveDirectory(ifd);
        });
        ImageMetadata.Read(source).Exif.Should().BeNull();

        var edited = ImageMetadata.EditExif(source, exif => exif.SetText(ExifIfd.Image, ExifTags.Copyright, "(c) 2026"));

        var exif = ImageMetadata.Read(edited).Exif!;
        exif.Copyright.Should().Be("(c) 2026");
        exif.Entries.Count.Should().Be(1);
    }

    [Fact]
    public void A_block_too_large_for_a_jpeg_segment_is_refused()
    {
        var source = File.ReadAllBytes(Path.Combine(Files, "GPS.jpg"));

        var refused = Assert.Throws<ImagingException>(() =>
            ImageMetadata.EditExif(source, exif => exif.SetRaw(ExifIfd.Exif, 0x9286, ExifType.Undefined, new byte[70_000])));

        refused.Reason.Should().Be(ImagingError.InvalidMetadata);
        ((MetadataException)refused.InnerException!).Reason.Should().Be(MetadataError.TooLarge);
    }

    [Fact]
    public void Removing_gps_from_a_file_without_it_changes_nothing()
    {
        var source = File.ReadAllBytes(Path.Combine(Files, "Canon.jpg"));

        ImageMetadata.RemoveGps(source).Should().Equal(source);
    }

    [Fact]
    public void A_format_without_a_metadata_writer_is_refused()
    {
        var gif = new byte[] { (byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'9', (byte)'a', 1, 0, 1, 0, 0, 0, 0, (byte)';' };

        var refused = Assert.Throws<ImagingException>(() => ImageMetadata.RemoveGps(gif));

        refused.Reason.Should().Be(ImagingError.UnsupportedFormat);
    }
}
