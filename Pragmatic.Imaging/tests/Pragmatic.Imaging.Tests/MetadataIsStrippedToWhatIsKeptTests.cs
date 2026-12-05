using System.Buffers.Binary;
using Pragmatic.Imaging.Codecs.Metadata;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     <see cref="ImageMetadata.Strip" /> keeps what <see cref="KeptMetadata" /> names and nothing else, without re-encoding:
///     a camera file (ExifTool's Canon.jpg) given a colour profile, a comment, IPTC, XMP and a maker's own segment loses
///     each one not kept, and keeps its tables, frame header and entropy-coded data byte for byte.
/// </summary>
public class MetadataIsStrippedToWhatIsKeptTests
{
    private static readonly string Files = Path.Combine(AppContext.BaseDirectory, "References", "Exif");

    private static readonly byte[] Icc = Segment(0xE2, [.. "ICC_PROFILE\0"u8, 1, 1, .. "profile"u8]);
    private static readonly byte[] Comment = Segment(0xFE, "a comment"u8.ToArray());
    private static readonly byte[] Iptc = Segment(0xED, "Photoshop 3.0\0iptc"u8.ToArray());
    private static readonly byte[] Xmp = Segment(0xE1, "http://ns.adobe.com/xap/1.0/\0<x:xmpmeta>where</x:xmpmeta>"u8.ToArray());
    private static readonly byte[] Maker = Segment(0xE3, "a maker's own"u8.ToArray());

    [Fact]
    public void Nothing_kept_leaves_no_metadata_and_the_image_untouched()
    {
        var source = Camera();

        var stripped = ImageMetadata.Strip(source, KeptMetadata.None);

        ImageMetadata.Read(stripped).Exif.Should().BeNull();
        foreach (var segment in (byte[][])[Icc, Comment, Iptc, Xmp, Maker])
            Contains(stripped, segment).Should().BeFalse();
        Image(stripped).Should().Equal(Image(source));
    }

    [Fact]
    public void Each_kind_kept_stays_byte_for_byte_and_the_others_go()
    {
        var source = Camera();

        var stripped = ImageMetadata.Strip(source, KeptMetadata.ColourProfile | KeptMetadata.Comments | KeptMetadata.Iptc);

        Contains(stripped, Icc).Should().BeTrue();
        Contains(stripped, Comment).Should().BeTrue();
        Contains(stripped, Iptc).Should().BeTrue();
        Contains(stripped, Xmp).Should().BeFalse();
        Contains(stripped, Maker).Should().BeFalse();
        ImageMetadata.Read(stripped).Exif.Should().BeNull();
    }

    [Fact]
    public void Copyright_and_orientation_are_kept_alone_in_the_exif()
    {
        var source = ImageMetadata.EditExif(Camera(), exif => exif
            .SetText(ExifIfd.Image, ExifTags.Artist, "Ada")
            .SetText(ExifIfd.Image, ExifTags.Copyright, "(c) Ada")
            .SetShort(ExifIfd.Image, ExifTags.Orientation, 6));

        var stripped = ImageMetadata.Strip(source, KeptMetadata.Orientation | KeptMetadata.Copyright);

        var exif = ImageMetadata.Read(stripped).Exif!;
        exif.Artist.Should().Be("Ada");
        exif.Copyright.Should().Be("(c) Ada");
        exif.Orientation.Should().Be(6);
        exif.Entries.Count.Should().Be(3);
        exif.HasThumbnail.Should().BeFalse();
        exif.BigEndian.Should().Be(ImageMetadata.Read(source).Exif!.BigEndian);
    }

    [Fact]
    public void Strip_exif_is_the_selective_strip_with_its_declared_set()
    {
        var source = Camera();

        ImageConverter.StripExif(source).Should().Equal(ImageMetadata.Strip(source, MetadataStripper.StripExifKeeps));
    }

    [Fact]
    public void A_png_loses_its_xmp_and_time_and_keeps_its_text_when_comments_are_kept()
    {
        var png = File.ReadAllBytes(Path.Combine(Files, "GPS.png"));
        var xmp = Chunk("iTXt", [.. "XML:com.adobe.xmp\0\0\0\0\0"u8, .. "<x:xmpmeta/>"u8]);
        var text = Chunk("tEXt", "Comment\0kept"u8.ToArray());
        var time = Chunk("tIME", [0x07, 0xEA, 11, 30, 4, 0, 0]);
        byte[] source = [.. png.AsSpan(0, 33), .. xmp, .. text, .. time, .. png.AsSpan(33)];

        var stripped = ImageMetadata.Strip(source, KeptMetadata.Comments);

        Contains(stripped, xmp).Should().BeFalse();
        Contains(stripped, time).Should().BeFalse();
        Contains(stripped, text).Should().BeTrue();
        ImageMetadata.Read(stripped).Exif.Should().BeNull();
    }

    [Fact]
    public void A_hostile_exif_block_is_removed_rather_than_refused()
    {
        // A one-entry IFD0 whose Exif pointer points back at itself.
        byte[] tiff = [.. "MM\0*"u8, 0, 0, 0, 8, 0, 1, 0x87, 0x69, 0, 4, 0, 0, 0, 1, 0, 0, 0, 8, 0, 0, 0, 0];
        var source = Insert(Camera(), Segment(0xE1, [.. "Exif\0\0"u8, .. tiff]), first: true);

        var stripped = ImageMetadata.Strip(source, KeptMetadata.Copyright);

        ImageMetadata.Read(stripped).Exif.Should().BeNull();
    }

    [Fact]
    public void A_format_without_a_metadata_writer_is_refused()
    {
        var gif = new byte[] { (byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'9', (byte)'a', 1, 0, 1, 0, 0, 0, 0, (byte)';' };

        var refused = Assert.Throws<ImagingException>(() => ImageMetadata.Strip(gif, KeptMetadata.None));

        refused.Reason.Should().Be(ImagingError.UnsupportedFormat);
    }

    // Canon.jpg with a colour profile, a comment, IPTC, XMP and a maker's segment after its EXIF.
    private static byte[] Camera()
    {
        var canon = File.ReadAllBytes(Path.Combine(Files, "Canon.jpg"));
        return Insert(canon, [.. Icc, .. Comment, .. Iptc, .. Xmp, .. Maker], first: false);
    }

    // The segments inserted after SOI and the JFIF APP0 (first) or after every segment before the frame header.
    private static byte[] Insert(byte[] jpeg, byte[] segments, bool first)
    {
        var at = 2;
        if (jpeg[3] == 0xE0)
            at += Length(jpeg, at);
        if (!first)
        {
            while (jpeg[at + 1] is >= 0xE0 and <= 0xEF)
                at += Length(jpeg, at);
        }

        return [.. jpeg.AsSpan(0, at), .. segments, .. jpeg.AsSpan(at)];
    }

    private static int Length(byte[] jpeg, int at) => 2 + BinaryPrimitives.ReadUInt16BigEndian(jpeg.AsSpan(at + 2));

    // What a decoder reads: SOI, the segments that are not application data or comments, the scan and what follows.
    private static byte[] Image(byte[] jpeg)
    {
        var image = new List<byte>(jpeg.AsSpan(0, 2).ToArray());
        var at = 2;
        while (jpeg[at + 1] != 0xDA)
        {
            var length = Length(jpeg, at);
            if (jpeg[at + 1] is not (>= 0xE0 and <= 0xEF or 0xFE))
                image.AddRange(jpeg.AsSpan(at, length));
            at += length;
        }

        image.AddRange(jpeg.AsSpan(at));
        return [.. image];
    }

    private static byte[] Segment(byte marker, byte[] data)
    {
        var segment = new byte[4 + data.Length];
        segment[0] = 0xFF;
        segment[1] = marker;
        BinaryPrimitives.WriteUInt16BigEndian(segment.AsSpan(2), (ushort)(2 + data.Length));
        data.CopyTo(segment, 4);
        return segment;
    }

    // A PNG chunk; its CRC is left zero, which nothing on this path checks.
    private static byte[] Chunk(string type, byte[] data)
    {
        var chunk = new byte[12 + data.Length];
        BinaryPrimitives.WriteInt32BigEndian(chunk, data.Length);
        System.Text.Encoding.ASCII.GetBytes(type).CopyTo(chunk, 4);
        data.CopyTo(chunk, 8);
        return chunk;
    }

    private static bool Contains(byte[] file, byte[] part) => file.AsSpan().IndexOf(part) >= 0;
}
