using System.Buffers.Binary;
using System.Diagnostics;
using System.Text.Json;
using Pragmatic.Imaging.Codecs.Jpeg2000;
using Pragmatic.Testing.Assertions;
using Pragmatic.Testing.Visual;

namespace Pragmatic.Imaging.Codecs.Tests.Jpeg2000;

public sealed class Jpeg2000DecoderTests
{
    private static readonly string Files = Path.Combine(AppContext.BaseDirectory, "References", "Jpeg2000");

    [Fact]
    public void TheFiles_AreEachListedWithTheirProvenance() => ReferenceManifest.AssertComplete(Files);

    public static TheoryData<string> Codestreams() => [.. Directory.EnumerateFiles(Files, "*.j2k").Select(p => Path.GetFileNameWithoutExtension(p)).Order()];

    [Theory]
    [MemberData(nameof(Codestreams))]
    public void Decode_OfAReferenceCodestream_GivesOpenJpegsSamples(string name)
    {
        var reference = Directory.EnumerateFiles(Files, name + ".p?m").Single();
        var (width, height, maxval, channels) = ReadPnm(reference);
        // A lossless reference is the image coded; a lossy one is OpenJPEG's floating-point decode, a level away at most.
        var tolerance = IsLossless(Path.GetFileName(reference)) ? 0 : 1;

        var image = Jpeg2000Decoder.Decode(File.ReadAllBytes(Path.Combine(Files, name + ".j2k")));

        image.Components.Should().HaveCount(channels.Length, name);
        for (var c = 0; c < channels.Length; c++)
        {
            var component = image.Components[c];
            (component.Width, component.Height).Should().Be((width, height), $"{name}: component {c}");
            ((1 << component.Precision) - 1).Should().Be(maxval, $"{name}: component {c}");
            var worst = 0;
            for (var y = 0; y < height; y++)
            {
                var row = component.Row(y);
                for (var x = 0; x < width; x++)
                    worst = Math.Max(worst, Math.Abs(row[x] - channels[c][y * width + x]));
            }

            worst.Should().BeLessThanOrEqualTo(tolerance, $"{name}: component {c}");
        }
    }

    [Fact]
    public void Decode_OfAGridLargerThanTheLimit_ThrowsBeforeAllocatingIt()
    {
        var codestream = File.ReadAllBytes(Path.Combine(Files, "grey-reversible.j2k"));
        // Xsiz and Ysiz, then the tile's size, all at their largest.
        foreach (var at in new[] { 8, 12, 24, 28 })
            BinaryPrimitives.WriteUInt32BigEndian(codestream.AsSpan(at), uint.MaxValue);
        var before = GC.GetAllocatedBytesForCurrentThread();

        var error = Assert.Throws<ImageDecodeException>(() => Jpeg2000Decoder.Decode(codestream, maxPixels: 1 << 20));

        error.Message.Should().Contain("limit");
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(1 << 20);
    }

    [Fact]
    public void Decode_OfATruncatedCodestream_KeepsWhatTheLowerResolutionsHold()
    {
        // Layer-resolution order puts the lowest resolution first: a codestream cut short still gives a blurred image.
        var codestream = File.ReadAllBytes(Path.Combine(Files, "grey-reversible.j2k"));
        var (width, height, _, channels) = ReadPnm(Path.Combine(Files, "grey-reversible.pgm"));

        var image = Jpeg2000Decoder.Decode(codestream.AsMemory(0, codestream.Length / 3));

        var error = 0L;
        for (var y = 0; y < height; y++)
        {
            var row = image.Components[0].Row(y);
            for (var x = 0; x < width; x++)
                error += Math.Abs(row[x] - channels[0][y * width + x]);
        }

        (error / (width * height)).Should().BeLessThan(16);
    }

    [Fact]
    public void Decode_OfATiledCodestream_SaysTilesAreNotReadYet()
    {
        var codestream = File.ReadAllBytes(Path.Combine(Files, "grey-reversible.j2k"));
        // XTsiz halved: two tiles across.
        BinaryPrimitives.WriteUInt32BigEndian(codestream.AsSpan(24), 100);

        Assert.Throws<ImageDecodeException>(() => Jpeg2000Decoder.Decode(codestream)).Message.Should().Contain("tile");
    }

    [Fact]
    public void Decode_OfDamagedCodestreams_EndsInAnImageOrATypedErrorInTime()
    {
        var codestreams = Directory.EnumerateFiles(Files, "*.j2k").Order().Select(File.ReadAllBytes).ToArray();
        var random = new Random(993);
        var decoded = 0;
        for (var round = 0; round < 400; round++)
        {
            var codestream = (byte[])codestreams[round % codestreams.Length].Clone();
            var length = codestream.Length;
            switch (round % 4)
            {
                case 0:
                    for (var i = 0; i < 1 + random.Next(4); i++)
                        codestream[random.Next(codestream.Length)] ^= (byte)(1 << random.Next(8));
                    break;
                case 1:
                    length = random.Next(codestream.Length);
                    break;
                case 2:
                    // A byte of the main header: a size, a style, a quantization.
                    codestream[random.Next(Math.Min(codestream.Length, 120))] = (byte)random.Next(256);
                    break;
                default:
                    // A declared size: the grid's, its offset's or the tile's.
                    BinaryPrimitives.WriteInt32BigEndian(codestream.AsSpan(8 + random.Next(8) * 4), random.Next());
                    break;
            }

            var clock = Stopwatch.StartNew();
            try
            {
                Jpeg2000Decoder.Decode(codestream.AsMemory(0, length), 1 << 24, Deadline(clock, TimeSpan.FromSeconds(5)));
                decoded++;
            }
            catch (ImageDecodeException)
            {
                // A typed error is one of the two ends a damaged codestream may come to.
            }

            clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(6), $"round {round}");
        }

        decoded.Should().BeGreaterThan(0);
    }

    private static Action Deadline(Stopwatch clock, TimeSpan limit) => () =>
    {
        if (clock.Elapsed > limit)
            throw new ImageDecodeException("JPEG 2000: past the deadline.");
    };

    private static bool IsLossless(string reference)
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(Files, ReferenceManifest.FileName)));
        return manifest.RootElement.GetProperty("references").GetProperty(reference).GetProperty("lossless").GetBoolean();
    }

    // A binary PGM or PPM, its samples split into channels.
    private static (int Width, int Height, int MaxValue, int[][] Channels) ReadPnm(string path)
    {
        var data = File.ReadAllBytes(path);
        var position = 0;
        var fields = new string[4];
        for (var f = 0; f < 4; f++)
        {
            while (char.IsWhiteSpace((char)data[position]) || data[position] == '#')
            {
                // OpenJPEG writes a comment line after the magic number.
                if (data[position] == '#')
                    position = Array.IndexOf(data, (byte)'\n', position);
                position++;
            }

            var start = position;
            while (!char.IsWhiteSpace((char)data[position]))
                position++;
            fields[f] = System.Text.Encoding.ASCII.GetString(data, start, position - start);
        }

        position++;
        var channelCount = fields[0] == "P6" ? 3 : 1;
        int width = int.Parse(fields[1]), height = int.Parse(fields[2]), maxval = int.Parse(fields[3]);
        var bytes = maxval > 255 ? 2 : 1;
        var channels = new int[channelCount][];
        for (var c = 0; c < channelCount; c++)
            channels[c] = new int[width * height];
        for (var i = 0; i < width * height; i++)
        {
            for (var c = 0; c < channelCount; c++)
            {
                var at = position + (i * channelCount + c) * bytes;
                channels[c][i] = bytes == 2 ? data[at] << 8 | data[at + 1] : data[at];
            }
        }

        return (width, height, maxval, channels);
    }
}
