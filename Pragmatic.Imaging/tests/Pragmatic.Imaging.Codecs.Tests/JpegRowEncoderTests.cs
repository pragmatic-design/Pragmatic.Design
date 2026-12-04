using Pragmatic.Imaging.Codecs.Jpeg;
using Xunit;

namespace Pragmatic.Imaging.Codecs.Tests;

/// <summary>
///     A JPEG written from rows (#988) is the whole-image encoder's file, byte for byte, and holds the planes of one row of MCUs: the
///     sizes are chosen for the edges a band meets (a height that is not a multiple of sixteen, one below sixteen, an odd width, a
///     single pixel), at three qualities, with both kinds of Huffman coding.
/// </summary>
public class JpegRowEncoderTests
{
    public static TheoryData<int, int, int, bool, ChromaSubsampling> Cases()
    {
        var data = new TheoryData<int, int, int, bool, ChromaSubsampling>();
        foreach (var (width, height) in (ReadOnlySpan<(int, int)>)[(203, 151), (37, 9), (16, 16), (17, 33), (1, 1), (400, 300)])
        {
            foreach (var quality in (ReadOnlySpan<int>)[50, 85, 95])
            {
                foreach (var chroma in (ReadOnlySpan<ChromaSubsampling>)[ChromaSubsampling.Auto, ChromaSubsampling.Full, ChromaSubsampling.Half])
                {
                    data.Add(width, height, quality, true, chroma);
                    data.Add(width, height, quality, false, chroma);
                }
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Rows_give_the_bytes_of_the_whole_image(int width, int height, int quality, bool optimizeCoding, ChromaSubsampling chroma)
    {
        using var image = Noise(width, height);
        using var whole = new MemoryStream();
        JpegEncoder.Write(image, whole, quality, optimizeCoding, chroma: chroma);

        using var rows = new MemoryStream();
        using (var encoder = new JpegRowEncoder(width, height, rows, quality, optimizeCoding, chroma: chroma))
        {
            for (var y = 0; y < height; y++)
                encoder.Accept(image.Row(y));
            encoder.Finish();
        }

        Assert.True(whole.ToArray().AsSpan().SequenceEqual(rows.ToArray()), $"{width} x {height} at {quality}, {chroma}: the files differ");
    }

    [Fact]
    public void A_photograph_from_rows_gives_the_bytes_of_the_whole_image()
    {
        using var image = JpegDecoder.Decode(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "References", "Jpeg", "chelsea-444.jpg")));
        using var whole = new MemoryStream();
        JpegEncoder.Write(image, whole);

        using var rows = new MemoryStream();
        using (var encoder = new JpegRowEncoder(image.Width, image.Height, rows))
        {
            for (var y = 0; y < image.Height; y++)
                encoder.Accept(image.Row(y));
            encoder.Finish();
        }

        Assert.True(whole.ToArray().AsSpan().SequenceEqual(rows.ToArray()), "the files differ");
    }

    // 400 wide. At 4:2:0 sixteen RGBA rows are 25,600 bytes, and the planes of one row of MCUs 400 x 16 of luma and two of 200 x 8 of
    // chroma, 9,600. At 4:4:4 eight rows are 12,800 bytes, and the planes three of 400 x 8, 9,600. The whole image's planes at 1920
    // rows would be 1,152,000 at 4:2:0 and 2,304,000 at 4:4:4.
    [Theory]
    [InlineData(480, ChromaSubsampling.Half, 25_600 + 9_600)]
    [InlineData(1920, ChromaSubsampling.Half, 25_600 + 9_600)]
    [InlineData(480, ChromaSubsampling.Full, 12_800 + 9_600)]
    [InlineData(1920, ChromaSubsampling.Full, 12_800 + 9_600)]
    public void The_band_and_its_planes_do_not_grow_with_the_height_of_the_image(int height, ChromaSubsampling chroma, int bytes)
    {
        const int width = 400;
        using var image = Noise(width, height);
        var pool = new CountingArrayPool<byte>();
        using (var encoder = new JpegRowEncoder(width, height, Stream.Null, 85, optimizeCoding: true, profile: null, chroma, pool,
                   System.Buffers.ArrayPool<JpegCountingEmitter.Symbol>.Shared))
        {
            for (var y = 0; y < height; y++)
                encoder.Accept(image.Row(y));
            encoder.Finish();
        }

        Assert.Equal(bytes, pool.Peak);
        Assert.Equal(0, pool.Outstanding);
    }

    [Fact]
    public void Finishing_before_the_last_row_is_refused()
    {
        using var image = Noise(8, 20);
        using var encoder = new JpegRowEncoder(8, 20, Stream.Null);
        for (var y = 0; y < 19; y++)
            encoder.Accept(image.Row(y));

        var thrown = Assert.Throws<InvalidOperationException>(encoder.Finish);
        Assert.Contains("19 of the image's 20 rows", thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_row_past_the_last_is_refused()
    {
        using var image = Noise(8, 2);
        using var encoder = new JpegRowEncoder(8, 2, Stream.Null);
        encoder.Accept(image.Row(0));
        encoder.Accept(image.Row(1));

        Assert.Throws<InvalidOperationException>(() => encoder.Accept(image.Row(1)));
    }

    // Every sample from a 32-bit linear congruential generator: blocks with many symbols, so every Huffman code length is exercised.
    private static PixelBuffer Noise(int width, int height)
    {
        var image = new PixelBuffer(width, height);
        var state = (uint)(width * 31 + height);
        for (var y = 0; y < height; y++)
        {
            var row = image.Row(y);
            for (var x = 0; x < width; x++)
            {
                for (var c = 0; c < 3; c++)
                {
                    state = state * 1664525u + 1013904223u;
                    row[x * 4 + c] = (byte)(state >> 24);
                }

                row[x * 4 + 3] = 255;
            }
        }

        return image;
    }
}
