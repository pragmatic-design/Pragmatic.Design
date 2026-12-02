using System.Buffers.Binary;
using Pragmatic.Imaging.Codecs.Jpeg;
using Pragmatic.Imaging.Codecs.Transforms;
using Xunit;

namespace Pragmatic.Imaging.Codecs.Tests;

/// <summary>
///     A JPEG whose frame header is followed by no scan has no image (#1085): libjpeg refuses it ("JPEG datastream contains no
///     image"). Decoded, its planes would be pooled memory never written, the bytes of whatever image used it before. The files are
///     libjpeg-turbo's (<c>References/Jpeg</c>) cut before their first scan and closed with EOI.
/// </summary>
public class AJpegWithoutAScanIsRefusedTests
{
    private static readonly string Directory = Path.Combine(AppContext.BaseDirectory, "References", "Jpeg");

    // Not a colour a decode of these files would give everywhere: a grey plane of it comes out as this value in every channel.
    private const byte Left = 0xA5;

    [Theory]
    [InlineData("chelsea-420.jpg")]
    [InlineData("chelsea-grey.jpg")]
    [InlineData("chelsea-420-progressive.jpg")]
    public void Every_decode_of_a_file_with_no_scan_throws(string file)
    {
        var jpeg = WithoutScans(File.ReadAllBytes(Path.Combine(Directory, file)));

        Assert.Throws<ImageDecodeException>(() => JpegDecoder.Decode(jpeg).Dispose());
        Assert.Throws<ImageDecodeException>(() => JpegDecoder.DecodeComponents(jpeg, out _, out _, out _));
        using var rows = new PixelBuffer(203, 151);
        Assert.Throws<ImageDecodeException>(() => JpegDecoder.DecodeRows(jpeg, JpegScale.Full, new BufferRowSink(rows)));
    }

    // Grey, so that a plane of the value comes out as the value: in YCbCr it would be converted into another colour.
    [Fact]
    public void A_file_with_no_scan_hands_on_none_of_the_pools_bytes_and_returns_what_it_rented()
    {
        var jpeg = WithoutScans(File.ReadAllBytes(Path.Combine(Directory, "chelsea-grey.jpg")));
        var pool = new CountingArrayPool<byte>(Left);
        using var rows = new PixelBuffer(203, 151);
        rows.Pixels.Clear();

        Record.Exception(() => JpegDecoder.DecodeRows(jpeg, JpegScale.Full, new BufferRowSink(rows), pool));

        Assert.Equal(0, rows.Pixels.Count(Left));
        Assert.Equal(0, pool.Outstanding);
    }

    /// <summary>The file up to its first SOS, then EOI: SOI, the tables and the frame header, and no scan.</summary>
    private static byte[] WithoutScans(byte[] jpeg)
    {
        var position = 2;
        while (jpeg[position + 1] != JpegMarker.Sos)
        {
            Assert.Equal(0xFF, jpeg[position]);
            position += 2 + BinaryPrimitives.ReadUInt16BigEndian(jpeg.AsSpan(position + 2));
        }

        return [.. jpeg.AsSpan(0, position), 0xFF, JpegMarker.Eoi];
    }
}
