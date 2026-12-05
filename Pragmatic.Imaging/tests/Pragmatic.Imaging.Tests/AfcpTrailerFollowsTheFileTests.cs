using Pragmatic.Imaging.Codecs.Metadata;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     A JPEG's AFCP trailer gives each record as an offset from the start of the file, so an edit that changes the size of a
///     segment before it moves every record: after an EXIF, XMP or IPTC edit of ExifTool's <c>ExifTool.jpg</c>, a larger
///     file or a smaller one, each record the trailer points at is still the source's, byte for byte (#1065).
/// </summary>
public class AfcpTrailerFollowsTheFileTests
{
    private static readonly string Source = Path.Combine(AppContext.BaseDirectory, "References", "Iptc", "ExifTool.jpg");

    public static TheoryData<string> Edits() => ["exif", "xmp", "iptc"];

    [Theory]
    [MemberData(nameof(Edits))]
    public void Every_record_is_where_the_trailer_says_after_an_edit(string edit)
    {
        var source = File.ReadAllBytes(Source);
        var edited = edit switch
        {
            "exif" => ImageMetadata.EditExif(source, exif => exif.SetText(ExifIfd.Image, ExifTags.Artist, "Grace Hopper, a longer name")),
            "xmp" => ImageMetadata.EditXmp(source, xmp => xmp.SetText(XmpNamespaces.Photoshop, "Headline", "A headline")),
            _ => ImageMetadata.EditIptc(source, iptc => iptc.SetText(5, "Written by Pragmatic.Imaging")),
        };

        edited.Length.Should().NotBe(source.Length, "an edit that keeps the size moves nothing, and proves nothing");
        AfcpRecords.Read(source).Should().NotBeEmpty("ExifTool.jpg carries an AFCP trailer");
        AfcpRecords.Read(edited).Should().Equal(AfcpRecords.Read(source));
    }
}
