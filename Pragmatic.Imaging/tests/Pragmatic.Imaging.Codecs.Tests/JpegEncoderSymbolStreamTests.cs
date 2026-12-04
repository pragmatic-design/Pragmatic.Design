using System.Security.Cryptography;
using Pragmatic.Imaging.Codecs.Jpeg;
using Xunit;

namespace Pragmatic.Imaging.Codecs.Tests;

/// <summary>
///     Optimised coding walks the blocks into a stream of symbols before the Huffman tables can be fitted (#988). The stream holds what
///     the blocks produced, not the most every block could: the files are those the encoder wrote when it rented room for 66 symbols a
///     block, pinned by hash before the stream changed, and the bytes it asks for follow the symbols. Those files were 4:2:0 at every
///     quality, so every encode here asks for 4:2:0.
/// </summary>
public class JpegEncoderSymbolStreamTests
{
    private const int SymbolBytes = 4;

    // Written by the encoder at main df6dab10, on an AVX2 machine (the forward DCT's vector path, which the runners take too).
    public static TheoryData<string, int, string> Pinned() => new()
    {
        { "flat", 85, "b065115a2843a9120425d951f36aab0824a2dd27c58b827820b9fe481cba5672" },
        { "chelsea", 85, "90a48dac682725f4290d610a17f6396ba663ffd41cefa5b6755297b9ef6c6019" },
        { "chelsea", 50, "5bb6117351275e8db7e82570991cd92aba1120ff0ee2d313861786d78b6bcc48" },
        { "noise", 95, "69c21cb023c4462fab8e11288dc3eafb42465fb8ad7567b47ef999e294f2410a" },
    };

    [Theory]
    [MemberData(nameof(Pinned))]
    public void The_file_is_the_one_written_before_the_stream_followed_the_symbols(string image, int quality, string sha256)
    {
        using var pixels = Image(image);
        var pool = new CountingArrayPool<JpegCountingEmitter.Symbol>();

        var file = Encode(pixels, quality, pool);

        var actual = Convert.ToHexStringLower(SHA256.HashData(file));
        Assert.True(actual == sha256, $"{image} at {quality}: {actual}");
        Assert.Equal(0, pool.Outstanding);
    }

    [Fact]
    public void A_flat_image_holds_one_segment_of_symbols()
    {
        // 400 x 300 is 25 x 19 MCUs of six blocks: 2,850 blocks, each a DC of category 0 and an end of block, 5,700 symbols.
        // Room for 66 a block was 2,850 x 66 x 4 = 752,400 bytes; one segment of 8,192 symbols is 32,768.
        using var pixels = Image("flat");
        var pool = new CountingArrayPool<JpegCountingEmitter.Symbol>();

        Encode(pixels, 85, pool);

        Assert.Equal(8192 * SymbolBytes, pool.Peak);
    }

    [Fact]
    public void A_photograph_holds_a_third_of_the_room_every_block_could_take()
    {
        using var pixels = Image("chelsea");
        var pool = new CountingArrayPool<JpegCountingEmitter.Symbol>();

        Encode(pixels, 85, pool);

        var blocks = (pixels.Width + 15) / 16 * ((pixels.Height + 15) / 16) * 6;
        Assert.True(pool.Peak * 3 <= blocks * 66 * SymbolBytes, $"{pool.Peak:N0} bytes for {blocks:N0} blocks");
    }

    [Fact]
    public void A_stream_of_more_segments_than_the_first_list_holds_decodes_as_the_single_pass_does()
    {
        // 600 x 600 of noise at 95 is 38 x 38 MCUs, 8,664 blocks of nearly 64 symbols: some sixty segments, past the sixteen the list
        // of filled segments starts with. The single pass writes the same coefficients through the standard tables, so the two
        // files decode to the same pixels.
        using var pixels = Noise(600, 600);
        var pool = new CountingArrayPool<JpegCountingEmitter.Symbol>();

        var optimised = Encode(pixels, 95, pool);
        using var singlePass = new MemoryStream();
        JpegEncoder.Write(pixels, singlePass, 95, optimizeCoding: false, chroma: ChromaSubsampling.Half);

        Assert.True(pool.Peak > 16 * JpegCountingEmitter.SegmentLength * SymbolBytes, $"{pool.Peak:N0} bytes");
        Assert.Equal(0, pool.Outstanding);
        using var fromOptimised = JpegDecoder.Decode(optimised);
        using var fromSinglePass = JpegDecoder.Decode(singlePass.ToArray());
        Assert.True(fromOptimised.Pixels.SequenceEqual(fromSinglePass.Pixels), "the two files decode to different pixels");
    }

    private static byte[] Encode(PixelBuffer pixels, int quality, CountingArrayPool<JpegCountingEmitter.Symbol> pool)
    {
        using var output = new MemoryStream();
        JpegEncoder.Write(pixels, output, quality, optimizeCoding: true, profile: null, ChromaSubsampling.Half, pool);
        return output.ToArray();
    }

    private static PixelBuffer Image(string name) => name switch
    {
        "flat" => Filled(400, 300, (_, _, _) => 128),
        // Every sample from a 32-bit linear congruential generator: about as many symbols a block as a block can carry.
        "noise" => Noise(200, 150),
        "chelsea" => JpegDecoder.Decode(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "References", "Jpeg", "chelsea-444.jpg"))),
        _ => throw new ArgumentException(name),
    };

    private static PixelBuffer Noise(int width, int height)
    {
        var state = 12345u;
        return Filled(width, height, (_, _, _) =>
        {
            state = state * 1664525u + 1013904223u;
            return (byte)(state >> 24);
        });
    }

    private static PixelBuffer Filled(int width, int height, Func<int, int, int, byte> sample)
    {
        var image = new PixelBuffer(width, height);
        for (var y = 0; y < height; y++)
        {
            var row = image.Row(y);
            for (var x = 0; x < width; x++)
            {
                for (var c = 0; c < 3; c++)
                    row[x * 4 + c] = sample(x, y, c);
                row[x * 4 + 3] = 255;
            }
        }

        return image;
    }
}
