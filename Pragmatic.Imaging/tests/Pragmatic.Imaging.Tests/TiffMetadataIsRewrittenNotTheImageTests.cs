using System.Buffers.Binary;
using Pragmatic.Imaging.Codecs.Metadata;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     What writing a TIFF's metadata leaves behind and refuses: the old copies of what it replaced, a GPS directory above all,
///     are zeroed rather than orphaned; an edit that would change the image's own entries, or the second page, is refused; a
///     BigTIFF, whose 64-bit offsets the writer does not read, is refused; an edit that changes nothing leaves the file as it
///     was.
/// </summary>
public class TiffMetadataIsRewrittenNotTheImageTests
{
    private const ushort GpsPointer = 0x8825;

    private static readonly string References = Path.Combine(AppContext.BaseDirectory, "References");

    [Fact]
    public void RemoveGps_LeavesNoByteOfTheOldGpsDirectory()
    {
        var source = File.ReadAllBytes(Path.Combine(References, "Tiff", "custom_dir_EXIF_GPS.tiff"));
        var bigEndian = source[0] == 'M';
        var first = TiffTable.Read(source, TiffTable.U32(source.AsSpan(4), bigEndian), bigEndian)!;
        var gps = TiffTable.Read(source, TiffTable.U32(first.Fields.Single(f => f.Tag == GpsPointer).Field, bigEndian), bigEndian)!;
        var ranges = gps.Fields.Where(f => f.ValueOffset >= 0).Select(f => (Start: f.ValueOffset, f.ValueLength))
            .Append((Start: gps.Offset, ValueLength: gps.Length)).ToList();
        ranges.Should().HaveCountGreaterThan(1, "the GPS directory has values outside its table for their removal to show");

        var written = ImageMetadata.RemoveGps(source);

        foreach (var (start, length) in ranges)
        {
            source.AsSpan((int)start, (int)length).ContainsAnyExcept((byte)0).Should().BeTrue();
            written.AsSpan((int)start, (int)length).ContainsAnyExcept((byte)0).Should().BeFalse(
                $"bytes {start}..{start + length} of the old GPS directory survive");
        }
    }

    [Fact]
    public void A_value_something_kept_still_points_to_is_not_zeroed()
    {
        // ImageDescription shares its value with Artist; Make's value lies on the strip's pixels. Removing both leaves the
        // bytes, since Artist and the image still read them.
        var source = SharedValues();

        var written = ImageMetadata.EditExif(source, exif =>
        {
            exif.Remove(ExifIfd.Image, ImageDescription);
            exif.Remove(ExifIfd.Image, Make);
        });

        var read = ImageMetadata.Read(written).Exif!;
        read.Find(ExifIfd.Image, ImageDescription).Should().BeNull();
        read.Find(ExifIfd.Image, Make).Should().BeNull();
        read.Find(ExifIfd.Image, ExifTags.Artist)!.Value.ToArray().Should().Equal(SharedText);
        using var before = Codecs.Tiff.TiffDecoder.Decode(source);
        using var after = Codecs.Tiff.TiffDecoder.Decode(written);
        after.Pixels.SequenceEqual(before.Pixels).Should().BeTrue("the strip under Make's old value is the image");
    }

    [Fact]
    public void EditExif_ThatChangesNothing_ReturnsTheFileAsItWas()
    {
        var source = File.ReadAllBytes(Path.Combine(References, "Tiff", "custom_dir_EXIF_GPS.tiff"));

        var written = ImageMetadata.EditExif(source, _ => { });

        written.Should().Equal(source);
    }

    [Fact]
    public void EditExif_ThatChangesAnEntryOfTheImage_IsRefused()
    {
        var source = File.ReadAllBytes(Path.Combine(References, "Exif", "ExifTool.tif"));

        var edit = () => ImageMetadata.EditExif(source, exif => exif.SetShort(ExifIfd.Image, 0x0100, 1));

        edit.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void EditExif_ThatChangesTheSecondPage_IsRefused()
    {
        var source = File.ReadAllBytes(Path.Combine(References, "Tiff", "coffee-two-pages.tiff"));

        var edit = () => ImageMetadata.EditExif(source, exif => exif.RemoveDirectory(ExifIfd.Thumbnail));

        edit.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData("II+\0")]
    [InlineData("MM\0+")]
    public void A_BigTiff_IsRefused(string header)
    {
        var bigTiff = new byte[64];
        System.Text.Encoding.ASCII.GetBytes(header).CopyTo(bigTiff, 0);

        var edit = () => ImageMetadata.EditExif(bigTiff, exif => exif.SetText(ExifIfd.Image, ExifTags.Artist, "a"));
        var strip = () => ImageMetadata.Strip(bigTiff, KeptMetadata.Orientation);
        var iptc = () => MetadataWriter.ReplaceIptc(bigTiff, [1]);

        edit.Should().Throw<ImagingException>().Which.Reason.Should().Be(ImagingError.UnsupportedFormat);
        strip.Should().Throw<ImagingException>().Which.Reason.Should().Be(ImagingError.UnsupportedFormat);
        iptc.Should().Throw<NotSupportedException>();
    }

    private const ushort ImageDescription = 0x010E, Make = 0x010F;

    private static readonly byte[] SharedText = "Shared!\0"u8.ToArray();

    // A little-endian 8x1 grey TIFF whose ImageDescription and Artist name the same 8 bytes, and whose Make names the
    // 8 bytes of its strip.
    private static byte[] SharedValues()
    {
        const int entries = 11, shared = 8 + 2 + 12 * entries + 4, strip = shared + 8;
        var tiff = new byte[strip + 8];
        "II*\0"u8.CopyTo(tiff);
        BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(4), 8);
        BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(8), entries);
        (ushort Tag, ushort Type, uint Count, uint Value)[] fields =
        [
            (256, 3, 1, 8), (257, 3, 1, 1), (258, 3, 1, 8), (259, 3, 1, 1), (262, 3, 1, 1), (ImageDescription, 2, 8, shared),
            (Make, 2, 8, strip), (273, 4, 1, strip), (278, 3, 1, 1), (279, 4, 1, 8), (ExifTags.Artist, 2, 8, shared),
        ];
        for (var i = 0; i < fields.Length; i++)
        {
            var at = tiff.AsSpan(10 + 12 * i);
            BinaryPrimitives.WriteUInt16LittleEndian(at, fields[i].Tag);
            BinaryPrimitives.WriteUInt16LittleEndian(at[2..], fields[i].Type);
            BinaryPrimitives.WriteUInt32LittleEndian(at[4..], fields[i].Count);
            BinaryPrimitives.WriteUInt32LittleEndian(at[8..], fields[i].Value);
        }

        SharedText.CopyTo(tiff, shared);
        new byte[] { 16, 48, 80, 112, 144, 176, 208, 240 }.CopyTo(tiff.AsSpan(strip));
        return tiff;
    }
}
