using Pragmatic.Imaging.Codecs.Jpeg;
using Pragmatic.Imaging.Codecs.Tests.Workload;
using Pragmatic.Imaging.Codecs.Transforms;
using Xunit;

namespace Pragmatic.Imaging.Codecs.Tests;

/// <summary>
///     A sequential JPEG decoded to rows holds its component planes as rings of three bands (#988): the rows are the whole decode's,
///     byte for byte, and the planes the decoder asks for do not grow with the image's height. The files are one of each kind
///     libjpeg-turbo writes (<c>References/Jpeg</c>, with their provenance in its manifest); a progressive one keeps whole planes,
///     which is also the control that the count sees the planes.
/// </summary>
public class JpegBandedDecodeTests
{
    private static readonly string Directory = Path.Combine(AppContext.BaseDirectory, "References", "Jpeg");

    private static readonly string[] Files =
    [
        "chelsea-444.jpg", "chelsea-422.jpg", "chelsea-420.jpg", "chelsea-420-restart.jpg", "chelsea-422-restart-rows.jpg",
        "chelsea-420-progressive.jpg", "chelsea-grey.jpg", "chelsea-grey-restart.jpg",
    ];

    public static TheoryData<string, JpegScale> EveryFileAtEveryScale()
    {
        var data = new TheoryData<string, JpegScale>();
        foreach (var file in Files)
        {
            foreach (var scale in (JpegScale[])[JpegScale.Full, JpegScale.Half, JpegScale.Quarter, JpegScale.Eighth])
                data.Add(file, scale);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(EveryFileAtEveryScale))]
    public void A_decode_to_rows_gives_the_bytes_of_the_whole_decode(string file, JpegScale scale)
    {
        var jpeg = File.ReadAllBytes(Path.Combine(Directory, file));

        using var whole = JpegDecoder.Decode(jpeg, scale);
        using var rows = new PixelBuffer(whole.Width, whole.Height);
        JpegDecoder.DecodeRows(jpeg, scale, new BufferRowSink(rows));

        AssertSameBytes(whole, rows);
    }

    // The 203 × 151 crop. Banded, a plane is three bands tall: at 4:2:0 a band is an MCU row, 16 luma rows and 8 chroma rows,
    // at 4:4:4, 4:2:2 and in grey 8 rows of each; the stride is the padded width, 26 blocks of luma and 13 of halved chroma.
    [Theory]
    [InlineData("chelsea-420.jpg", (208 * 48) + (2 * 104 * 24))]
    [InlineData("chelsea-420-restart.jpg", (208 * 48) + (2 * 104 * 24))]
    [InlineData("chelsea-422.jpg", (208 * 24) + (2 * 104 * 24))]
    [InlineData("chelsea-444.jpg", 3 * 208 * 24)]
    [InlineData("chelsea-grey.jpg", 208 * 24)]
    // Progressive: whole planes, 10 MCU rows of 4:2:0.
    [InlineData("chelsea-420-progressive.jpg", (208 * 160) + (2 * 104 * 80))]
    public void The_planes_held_are_three_bands_tall_unless_the_file_is_progressive(string file, int planeBytes)
    {
        var jpeg = File.ReadAllBytes(Path.Combine(Directory, file));
        var pool = new CountingArrayPool<byte>();

        using var rows = new PixelBuffer(203, 151);
        JpegDecoder.DecodeRows(jpeg, JpegScale.Full, new BufferRowSink(rows), pool);

        Assert.Equal(planeBytes, pool.Peak);
        Assert.Equal(0, pool.Outstanding);
    }

    // 640 wide at 4:2:0: a band is 16 luma rows at full size, 2 at an eighth.
    [Theory]
    [InlineData(JpegScale.Full, (640 * 48) + (2 * 320 * 24))]
    [InlineData(JpegScale.Eighth, (80 * 6) + (2 * 40 * 3))]
    public void The_planes_do_not_grow_with_the_height_of_the_image(JpegScale scale, int planeBytes)
    {
        foreach (var height in (int[])[480, 1920])
        {
            var jpeg = SkiaOracle.EncodeJpegRgba(SyntheticPhoto.Rgba(640, height), 640, height, 90);
            var pool = new CountingArrayPool<byte>();

            var (width, decodedHeight) = JpegDecoder.DecodedSize(jpeg, scale);
            using var rows = new PixelBuffer(width, decodedHeight);
            JpegDecoder.DecodeRows(jpeg, scale, new BufferRowSink(rows), pool);

            Assert.Equal(planeBytes, pool.Peak);
            using var whole = JpegDecoder.Decode(jpeg, scale);
            AssertSameBytes(whole, rows);
        }
    }

    [Fact]
    public void A_greyscale_plane_does_not_grow_with_the_height_either()
    {
        foreach (var height in (int[])[480, 1920])
        {
            var gray = new byte[640 * height];
            for (var i = 0; i < gray.Length; i++)
                gray[i] = (byte)((i % 640) / 3 + (i / 640 % 7) * 9);
            var jpeg = SkiaOracle.EncodeJpegGray8(gray, 640, height, 90);
            var pool = new CountingArrayPool<byte>();

            using var rows = new PixelBuffer(640, height);
            JpegDecoder.DecodeRows(jpeg, JpegScale.Full, new BufferRowSink(rows), pool);

            Assert.Equal(640 * 24, pool.Peak);
            using var whole = JpegDecoder.Decode(jpeg);
            AssertSameBytes(whole, rows);
        }
    }

    [Fact]
    public void A_file_cut_short_inside_its_scan_fails_and_gives_its_planes_back()
    {
        var jpeg = File.ReadAllBytes(Path.Combine(Directory, "chelsea-420.jpg"));
        var cut = jpeg.AsMemory(0, jpeg.Length / 2);
        var pool = new CountingArrayPool<byte>();

        using var rows = new PixelBuffer(203, 151);
        Assert.Throws<ImageDecodeException>(() => JpegDecoder.DecodeRows(cut, JpegScale.Full, new BufferRowSink(rows), pool));

        Assert.True(pool.Peak > 0, "the cut happens inside the scan, after the planes were rented");
        Assert.Equal(0, pool.Outstanding);
    }

    private static void AssertSameBytes(PixelBuffer expected, PixelBuffer actual)
    {
        Assert.Equal((expected.Width, expected.Height), (actual.Width, actual.Height));
        var a = expected.Pixels;
        var b = actual.Pixels;
        var first = a.CommonPrefixLength(b);
        Assert.True(first == a.Length && a.Length == b.Length,
            $"the rows differ first at byte {first}: row {first / (expected.Width * 4)}, column {first % (expected.Width * 4) / 4}");
    }
}
