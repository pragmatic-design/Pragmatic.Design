using System.Buffers.Binary;
using System.Diagnostics;
using Pragmatic.Imaging.Codecs.Jbig2;
using Pragmatic.Testing.Assertions;
using Pragmatic.Testing.Visual;

namespace Pragmatic.Imaging.Codecs.Tests.Jbig2;

public sealed class Jbig2DecoderTests
{
    private static readonly string Files = Path.Combine(AppContext.BaseDirectory, "References", "Jbig2");
    private static readonly byte[] FileId = [0x97, 0x4A, 0x42, 0x32, 0x0D, 0x0A, 0x1A, 0x0A];

    [Fact]
    public void TheFiles_AreEachListedWithTheirProvenance() => ReferenceManifest.AssertComplete(Files);

    public static TheoryData<string> Streams() => [.. Directory.EnumerateFiles(Files, "*.jb2").Select(p => Path.GetFileNameWithoutExtension(p)).Order()];

    [Theory]
    [MemberData(nameof(Streams))]
    public void Decode_OfAReferenceStream_GivesThePageOfItsReference(string name)
    {
        var (width, height, rows) = ReadPbm(Path.Combine(Files, name + ".pbm"));

        var page = Decode(File.ReadAllBytes(Path.Combine(Files, name + ".jb2")));

        page.Width.Should().Be(width, name);
        page.Height.Should().Be(height, name);
        for (var y = 0; y < height; y++)
            page.Row(y).ToArray().Should().Equal(rows[y], $"{name}: row {y}");
    }

    [Fact]
    public void DecodeEmbedded_WithGlobals_ReadsThemBeforeThePage()
    {
        // The page information segment moved to the globals: the page is the same as with it in the page stream.
        var stream = File.ReadAllBytes(Path.Combine(Files, "jbig2enc-generic-pdf.jb2"));
        var pageInfoLength = 11 + 19;
        var (width, height, rows) = ReadPbm(Path.Combine(Files, "jbig2enc-generic-pdf.pbm"));

        var page = Jbig2Decoder.DecodeEmbedded(stream.AsMemory(pageInfoLength), stream.AsMemory(0, pageInfoLength));

        (page.Width, page.Height).Should().Be((width, height));
        page.Row(height - 1).ToArray().Should().Equal(rows[height - 1]);
    }

    [Fact]
    public void Decode_OfAPageLargerThanTheLimit_ThrowsBeforeAllocatingIt()
    {
        var stream = Segment(0, 48, PageInfo(int.MaxValue, int.MaxValue));
        var before = GC.GetAllocatedBytesForCurrentThread();

        var error = Assert.Throws<ImageDecodeException>(() => Jbig2Decoder.DecodeEmbedded(stream, default, maxPixels: 1 << 20));

        error.Message.Should().Contain("limit");
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(1 << 20);
    }

    [Fact]
    public void Decode_OfARegionLargerThanTheLimit_Throws()
    {
        byte[] region = [.. RegionInfo(1 << 20, 1 << 20, 0, 0), 0, 3, 0xFF, 0xFD, 0xFF, 2, 0xFE, 0xFE, 0xFE];
        byte[] stream = [.. Segment(0, 48, PageInfo(64, 64)), .. Segment(1, 38, region)];

        Assert.Throws<ImageDecodeException>(() => Jbig2Decoder.DecodeEmbedded(stream, default, maxPixels: 1 << 20)).Message.Should().Contain("limit");
    }

    [Fact]
    public void Decode_OfManyRegionsThatTogetherPassTheLimit_Throws()
    {
        // Each region is within the limit, and costs no more than its 30 bytes; a thousand of them would be a thousand pages.
        var stream = new List<byte>(Segment(0, 48, PageInfo(1000, 1000)));
        byte[] region = [.. RegionInfo(1000, 1000, 0, 0), 0, 3, 0xFF, 0xFD, 0xFF, 2, 0xFE, 0xFE, 0xFE];
        for (var i = 1; i <= 1000; i++)
            stream.AddRange(Segment((uint)i, 38, region));
        var clock = Stopwatch.StartNew();

        Assert.Throws<ImageDecodeException>(() => Jbig2Decoder.DecodeEmbedded(stream.ToArray(), default, maxPixels: 1_000_000)).Message.Should().Contain("limit");
        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void Decode_OfARegionPlacedPastWhatAnIntHolds_LeavesThePageWhite()
    {
        // 0x80000000 as the region's X: a uint32 in the stream, int.MinValue if narrowed before it is clipped.
        byte[] region = [.. RegionInfo(8, 8, int.MinValue, 0), 0, 3, 0xFF, 0xFD, 0xFF, 2, 0xFE, 0xFE, 0xFE];
        byte[] stream = [.. Segment(0, 48, PageInfo(16, 16)), .. Segment(1, 38, region)];

        var page = Jbig2Decoder.DecodeEmbedded(stream, default);

        for (var y = 0; y < page.Height; y++)
            page.Row(y).ToArray().Should().Equal(new byte[2], $"row {y}");
    }

    [Fact]
    public void Decode_OfAHalftoneThatRefersToNoPatterns_ThrowsThatItHasNone()
    {
        byte[] stream = [.. Segment(0, 48, PageInfo(64, 64)), .. Segment(1, 22, [.. RegionInfo(8, 8, 0, 0), 0, .. new byte[20]])];

        Assert.Throws<ImageDecodeException>(() => Jbig2Decoder.DecodeEmbedded(stream, default)).Message.Should().Contain("pattern dictionary");
    }

    [Fact]
    public void Decode_OfATruncatedStream_KeepsTheRowsBeforeTheCut()
    {
        var stream = File.ReadAllBytes(Path.Combine(Files, "jbig2enc-generic-pdf.jb2"));
        var (_, _, rows) = ReadPbm(Path.Combine(Files, "jbig2enc-generic-pdf.pbm"));

        var page = Jbig2Decoder.DecodeEmbedded(stream.AsMemory(0, stream.Length * 3 / 4), default);

        page.Row(10).ToArray().Should().Equal(rows[10]);
    }

    [Fact]
    public void Decode_OfDamagedStreams_EndsInAPageOrATypedErrorInTime()
    {
        var streams = Directory.EnumerateFiles(Files, "*.jb2").Order().Select(File.ReadAllBytes).ToArray();
        var random = new Random(993);
        var decoded = 0;
        for (var round = 0; round < 400; round++)
        {
            var stream = (byte[])streams[round % streams.Length].Clone();
            var length = stream.Length;
            switch (round % 4)
            {
                case 0:
                    for (var i = 0; i < 1 + random.Next(4); i++)
                        stream[random.Next(stream.Length)] ^= (byte)(1 << random.Next(8));
                    break;
                case 1:
                    length = random.Next(stream.Length);
                    break;
                case 2:
                    stream[random.Next(stream.Length)] = (byte)random.Next(256);
                    break;
                default:
                    // A declared size: the page's or a region's width or height.
                    var at = Math.Min(stream.Length - 4, 11 + random.Next(4) * 4 + (stream[0] == 0x97 ? 13 : 0));
                    BinaryPrimitives.WriteInt32BigEndian(stream.AsSpan(at), random.Next());
                    break;
            }

            var clock = Stopwatch.StartNew();
            try
            {
                Decode(stream.AsMemory(0, length), maxPixels: 1 << 24, deadline: TimeSpan.FromSeconds(5));
                decoded++;
            }
            catch (ImageDecodeException)
            {
                // A typed error is one of the two ends a damaged stream may come to.
            }

            clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(6), $"round {round}");
        }

        decoded.Should().BeGreaterThan(0);
    }

    private static Jbig2Bitmap Decode(ReadOnlyMemory<byte> data, long maxPixels = Jbig2Decoder.DefaultMaxPixels, TimeSpan? deadline = null)
    {
        var clock = Stopwatch.StartNew();
        Action? checkpoint = deadline is { } limit
            ? () =>
            {
                if (clock.Elapsed > limit)
                    throw new ImageDecodeException("the test's deadline passed");
            }
            : null;
        return data.Span.StartsWith(FileId)
            ? Jbig2Decoder.DecodeFile(data, maxPixels, checkpoint)
            : Jbig2Decoder.DecodeEmbedded(data, default, maxPixels, checkpoint);
    }

    private static byte[] Segment(uint number, byte type, byte[] data)
    {
        var header = new byte[11];
        BinaryPrimitives.WriteUInt32BigEndian(header, number);
        header[4] = type;
        header[6] = 1;
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(7), (uint)data.Length);
        return [.. header, .. data];
    }

    private static byte[] PageInfo(int width, int height)
    {
        var data = new byte[19];
        BinaryPrimitives.WriteInt32BigEndian(data, width);
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(4), height);
        data[16] = 0x40;
        return data;
    }

    private static byte[] RegionInfo(int width, int height, int x, int y)
    {
        var data = new byte[17];
        BinaryPrimitives.WriteInt32BigEndian(data, width);
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(4), height);
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(8), x);
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(12), y);
        return data;
    }

    private static (int Width, int Height, byte[][] Rows) ReadPbm(string path)
    {
        var raw = File.ReadAllBytes(path);
        var at = 0;
        var fields = new List<string>();
        while (fields.Count < 3)
        {
            while (char.IsWhiteSpace((char)raw[at]))
                at++;
            var start = at;
            while (!char.IsWhiteSpace((char)raw[at]))
                at++;
            fields.Add(System.Text.Encoding.ASCII.GetString(raw, start, at - start));
        }

        fields[0].Should().Be("P4", path);
        int width = int.Parse(fields[1]), height = int.Parse(fields[2]), stride = (width + 7) / 8;
        at++;
        // The bits past the width are no pixel, and PBM leaves them open: jbig2dec sets them on a page whose default
        // pixel is black. The decoder keeps them 0, so they are cleared here to compare pixels only.
        var padding = (byte)(0xFF << ((8 - width % 8) % 8));
        var rows = new byte[height][];
        for (var y = 0; y < height; y++)
        {
            rows[y] = raw.AsSpan(at + y * stride, stride).ToArray();
            rows[y][^1] &= padding;
        }

        return (width, height, rows);
    }
}
