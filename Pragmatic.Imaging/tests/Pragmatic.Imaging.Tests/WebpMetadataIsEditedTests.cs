using System.Buffers.Binary;
using Pragmatic.Imaging.Codecs.Metadata;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     Writing a WebP's metadata, the cases ExifTool's reading does not reach: a strip keeps a WebP's orientation, which the
///     decoder does not apply; removing every EXIF tag removes the chunk and its flag; a chunk running past the end is a
///     damaged container; and IPTC, which a WebP has no place for, is refused.
/// </summary>
public class WebpMetadataIsEditedTests
{
    private static readonly string Files = Path.Combine(AppContext.BaseDirectory, "References", "WebP");

    [Fact]
    public void A_strip_keeps_the_orientation()
    {
        var turned = ImageMetadata.EditExif(Fixture("lossy-exif.webp"), exif => exif
            .SetShort(ExifIfd.Image, ExifTags.Orientation, 6)
            .SetText(ExifIfd.Image, ExifTags.Model, "A camera"));

        var stripped = ImageMetadata.Read(ImageMetadata.Strip(turned, KeptMetadata.Orientation)).Exif!;

        stripped.Orientation.Should().Be(6);
        stripped.Model.Should().BeNull();
    }

    [Fact]
    public void Removing_every_exif_tag_removes_the_chunk_and_its_flag()
    {
        var source = Fixture("lossy-exif.webp");
        Flags(source).Should().Be(Flags(source) | 0x08, "the source carries EXIF");

        var removed = ImageMetadata.EditExif(source, exif =>
        {
            foreach (var entry in exif.Entries.ToList())
                exif.Remove(entry.Ifd, entry.Tag);
            exif.SetThumbnail([]);
        });

        ImageMetadata.Read(removed).Exif.Should().BeNull();
        (Flags(removed) & 0x08).Should().Be(0);
        removed.AsSpan().IndexOf("EXIF"u8).Should().BeLessThan(0);
    }

    [Fact]
    public void A_bare_bitstream_gets_an_extended_header_only_when_it_carries_metadata()
    {
        var bare = Fixture("lossless-31x13.webp");
        bare.AsSpan().IndexOf("VP8X"u8).Should().BeLessThan(0);

        ImageMetadata.Strip(bare, KeptMetadata.Orientation).Should().Equal(bare);
        ImageMetadata.EditXmp(bare, xmp => xmp.SetText(XmpNamespaces.Basic, "Label", "Red")).AsSpan(12, 4).ToArray()
            .Should().Equal("VP8X"u8.ToArray());
    }

    [Fact]
    public void A_chunk_running_past_the_end_is_a_damaged_container()
    {
        var damaged = Fixture("lossy-31x13.webp");
        BinaryPrimitives.WriteUInt32LittleEndian(damaged.AsSpan(16), 1_000_000);

        var exception = Assert.Throws<ImagingException>(() => ImageMetadata.EditXmp(damaged, _ => { }));

        exception.Reason.Should().Be(ImagingError.DecodeFailed);
    }

    [Fact]
    public void Iptc_is_not_written_into_a_webp()
    {
        var exception = Assert.Throws<ImagingException>(() => ImageMetadata.EditIptc(Fixture("lossy-31x13.webp"), _ => { }));

        exception.Reason.Should().Be(ImagingError.UnsupportedFormat);
    }

    private static int Flags(byte[] webp) => webp.AsSpan(12, 4).SequenceEqual("VP8X"u8) ? webp[20] : 0;

    private static byte[] Fixture(string name) => File.ReadAllBytes(Path.Combine(Files, name));
}
