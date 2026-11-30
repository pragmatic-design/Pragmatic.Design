using System.Buffers.Binary;
using Pragmatic.Imaging.Codecs.Metadata;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     An EXIF block built to make a reader loop or allocate without end is refused with a typed error; one that is
///     merely damaged is read as far as it goes. The blocks are written here, big-endian, byte by byte.
/// </summary>
public class AHostileExifBlockIsRefusedTests
{
    private const ushort ExifPointer = 0x8769;

    [Fact]
    public void A_directory_that_points_to_itself_is_refused_as_cyclic()
    {
        // IFD0 at 8, its one entry the Exif pointer, pointing back at 8.
        var block = Tiff(8, (ExifPointer, 4, 1, 8));

        var refused = Assert.Throws<MetadataException>(() => ExifReader.Read(block));

        refused.Reason.Should().Be(MetadataError.Cyclic);
    }

    [Fact]
    public void A_chain_whose_next_directory_is_the_first_is_refused_as_cyclic()
    {
        var block = Tiff(8, (0x0112, 3, 1, 1 << 16));

        var refused = Assert.Throws<MetadataException>(() => ExifReader.Read(block));

        refused.Reason.Should().Be(MetadataError.Cyclic);
    }

    [Fact]
    public void A_directory_listing_more_entries_than_the_limit_is_refused()
    {
        var block = new byte[8 + 2 + 4];
        Header(block, 8);
        BinaryPrimitives.WriteUInt16BigEndian(block.AsSpan(8), 2000);

        var refused = Assert.Throws<MetadataException>(() => ExifReader.Read(block));

        refused.Reason.Should().Be(MetadataError.TooManyEntries);
    }

    [Fact]
    public void More_directories_than_the_limit_are_refused()
    {
        // IFD0 with an Exif pointer to a second directory: two, over a limit of one.
        var block = Tiff(0, (ExifPointer, 4, 1, 26));
        var extended = new byte[block.Length + 6];
        block.CopyTo(extended, 0);

        var refused = Assert.Throws<MetadataException>(() => ExifReader.Read(extended, new MetadataLimits { MaximumDirectories = 1 }));

        refused.Reason.Should().Be(MetadataError.TooManyEntries);
    }

    [Fact]
    public void A_block_over_the_size_limit_is_refused()
    {
        var block = new byte[200];
        Header(block, 8);

        var refused = Assert.Throws<MetadataException>(() => ExifReader.Read(block, new MetadataLimits { MaximumExifBytes = 100 }));

        refused.Reason.Should().Be(MetadataError.TooLarge);
    }

    [Fact]
    public void An_entry_pointing_past_the_end_is_skipped_and_the_rest_read()
    {
        // An ASCII Make of 100 characters at offset 5000, past the end, then a valid Orientation.
        var block = Tiff(0, (0x010F, 2, 100, 5000), (0x0112, 3, 1, 6 << 16));

        var exif = ExifReader.Read(block);

        exif!.Make.Should().BeNull();
        exif.Orientation.Should().Be(6);
    }

    [Fact]
    public void A_jpeg_whose_exif_loops_is_refused_with_the_metadata_error()
    {
        var tiff = Tiff(8, (ExifPointer, 4, 1, 8));
        var segment = new byte[4 + 6 + tiff.Length];
        segment[0] = 0xFF;
        segment[1] = 0xE1;
        BinaryPrimitives.WriteUInt16BigEndian(segment.AsSpan(2), (ushort)(segment.Length - 2));
        "Exif\0\0"u8.CopyTo(segment.AsSpan(4));
        tiff.CopyTo(segment, 10);
        byte[] jpeg = [0xFF, 0xD8, .. segment, 0xFF, 0xD9];

        var refused = Assert.Throws<ImagingException>(() => ImageMetadata.Read(jpeg));

        refused.Reason.Should().Be(ImagingError.InvalidMetadata);
    }

    // ExifTool's test images carry a placeholder in place of a thumbnail: `exiftool -m -b -ThumbnailImage GPS.jpg` (13.64)
    // prints these 28 bytes, after warning that they are not a JPEG.
    [Fact]
    public void The_thumbnail_ifd1_locates_is_read()
    {
        var exif = ImageMetadata.Read(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "References", "Exif", "GPS.jpg"))).Exif;

        exif!.HasThumbnail.Should().BeTrue();
        System.Text.Encoding.ASCII.GetString(exif.Thumbnail).Should().Be("<Dummy thumbnail image data>");
    }

    // A big-endian TIFF block: the header, IFD0 at 8 with these entries (tag, type, count, value or offset), then the
    // next-directory offset.
    private static byte[] Tiff(uint next, params (ushort Tag, ushort Type, uint Count, uint Value)[] entries)
    {
        var block = new byte[8 + 2 + entries.Length * 12 + 4];
        Header(block, 8);
        BinaryPrimitives.WriteUInt16BigEndian(block.AsSpan(8), (ushort)entries.Length);
        for (var i = 0; i < entries.Length; i++)
        {
            var at = 10 + i * 12;
            BinaryPrimitives.WriteUInt16BigEndian(block.AsSpan(at), entries[i].Tag);
            BinaryPrimitives.WriteUInt16BigEndian(block.AsSpan(at + 2), entries[i].Type);
            BinaryPrimitives.WriteUInt32BigEndian(block.AsSpan(at + 4), entries[i].Count);
            BinaryPrimitives.WriteUInt32BigEndian(block.AsSpan(at + 8), entries[i].Value);
        }

        BinaryPrimitives.WriteUInt32BigEndian(block.AsSpan(10 + entries.Length * 12), next);
        return block;
    }

    private static void Header(byte[] block, uint ifd0)
    {
        "MM\0*"u8.CopyTo(block);
        BinaryPrimitives.WriteUInt32BigEndian(block.AsSpan(4), ifd0);
    }
}
