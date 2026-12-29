using System.Buffers.Binary;
using System.Diagnostics;
using Pragmatic.Imaging.Codecs.Jpeg2000;
using Pragmatic.Testing.Assertions;
using Pragmatic.Testing.Visual;

namespace Pragmatic.Imaging.Codecs.Tests.Jpeg2000;

public sealed class Jpeg2000DecoderTests
{
    [Fact]
    public void TheFiles_AreEachListedWithTheirProvenance() => ReferenceManifest.AssertComplete(Jpeg2000References.Files);

    public static TheoryData<string> Inputs() => [.. Jpeg2000References.Inputs()];

    [Theory]
    [MemberData(nameof(Inputs))]
    public void Decode_OfAReference_GivesOpenJpegsSamples(string input)
    {
        var image = Jpeg2000Decoder.Decode(Jpeg2000References.Read(input));

        // opj_decompress writes an sYCC image as RGB.
        if (image.ColourSpace == Jpeg2000ColourSpace.Sycc)
            image = Jpeg2000Colour.ToRgb(image);
        AssertSamples(image, input);
    }

    [Theory]
    [InlineData("grey-layers.j2k", true)]
    [InlineData("grey-layers.j2k", false)]
    [InlineData("grey-sop-eph.j2k", true)]
    [InlineData("grey-sop-eph.j2k", false)]
    public void Decode_OfPackedPacketHeaders_GivesTheSamplesOfTheUnpackedCodestream(string input, bool inMainHeader)
    {
        var codestream = Jpeg2000References.Read(input);
        var packed = Jpeg2000PackedHeaders.Rewrite(codestream, Jpeg2000Decoder.PacketHeaders(codestream), inMainHeader);

        AssertSamples(Jpeg2000Decoder.Decode(packed), input);
    }

    [Fact]
    public void Decode_OfMarkersWithoutASegment_SkipsThem()
    {
        // 0xFF30 to 0xFF3F are markers alone, with no length after them (T.800 A.1): T.803's p0_02 holds one before SOT.
        var codestream = Jpeg2000References.Read("grey-reversible.j2k");
        var sot = 2;
        while (BinaryPrimitives.ReadUInt16BigEndian(codestream.AsSpan(sot)) != 0xFF90)
            sot += 2 + BinaryPrimitives.ReadUInt16BigEndian(codestream.AsSpan(sot + 2));
        var psot = BinaryPrimitives.ReadUInt32BigEndian(codestream.AsSpan(sot + 6));
        byte[] marked = [.. codestream.AsSpan(0, sot), 0xFF, 0x30, .. codestream.AsSpan(sot, 12), 0xFF, 0x3F, .. codestream.AsSpan(sot + 12)];
        if (psot != 0)
            BinaryPrimitives.WriteUInt32BigEndian(marked.AsSpan(sot + 2 + 6), psot + 2);

        AssertSamples(Jpeg2000Decoder.Decode(marked), "grey-reversible.j2k");
    }

    [Fact]
    public void Decode_OfAGridLargerThanTheLimit_ThrowsBeforeAllocatingIt()
    {
        var codestream = Jpeg2000References.Read("grey-reversible.j2k");
        // Xsiz and Ysiz, then the tile's size, all at their largest.
        foreach (var at in new[] { 8, 12, 24, 28 })
            BinaryPrimitives.WriteUInt32BigEndian(codestream.AsSpan(at), uint.MaxValue);
        var before = GC.GetAllocatedBytesForCurrentThread();

        var error = Assert.Throws<ImageDecodeException>(() => Jpeg2000Decoder.Decode(codestream, maxPixels: 1 << 20));

        error.Message.Should().Contain("limit");
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(1 << 20);
    }

    [Fact]
    public void Decode_OfTilesSmallerThanASample_ThrowsBeforeAllocatingThem()
    {
        var codestream = Jpeg2000References.Read("grey-reversible.j2k");
        // A grid of 1000 x 1000 in tiles of 1 x 1: a million tiles, past the 65,535 a tile-part can name.
        foreach (var (at, value) in new[] { (8, 1000u), (12, 1000u), (24, 1u), (28, 1u) })
            BinaryPrimitives.WriteUInt32BigEndian(codestream.AsSpan(at), value);
        var before = GC.GetAllocatedBytesForCurrentThread();

        Assert.Throws<ImageDecodeException>(() => Jpeg2000Decoder.Decode(codestream)).Message.Should().Contain("tiles");
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(1 << 20);
    }

    [Theory]
    [InlineData("grey-reversible.j2k")]
    [InlineData("ycc-rpcl.j2k")]
    public void Decode_OfATruncatedCodestream_KeepsWhatTheLowerResolutionsHold(string input)
    {
        // Resolution-first orders put the lowest resolution first: a codestream cut short still gives a blurred image.
        var codestream = Jpeg2000References.Read(input);
        var (channels, _) = Jpeg2000References.Decoded(input);

        var image = Jpeg2000Decoder.Decode(codestream.AsMemory(0, codestream.Length / 3));

        var reference = channels[0];
        var error = 0L;
        for (var y = 0; y < reference.Height; y++)
        {
            var row = image.Components[0].Row(y);
            for (var x = 0; x < reference.Width; x++)
                error += Math.Abs(row[x] - reference.Samples[y * reference.Width + x]);
        }

        (error / (reference.Width * reference.Height)).Should().BeLessThan(16, input);
    }

    [Fact]
    public void Decode_OfDamagedInputs_EndsInAnImageOrATypedErrorInTime()
    {
        var inputs = Jpeg2000References.Inputs().Select(Jpeg2000References.Read).ToArray();
        var random = new Random(993);
        var decoded = 0;
        for (var round = 0; round < 600; round++)
        {
            var input = (byte[])inputs[round % inputs.Length].Clone();
            var length = input.Length;
            // A JP2 file's codestream starts past its boxes; the header bytes to damage are those of the codestream.
            var codestream = input.AsSpan().IndexOf([(byte)0xFF, (byte)0x4F, (byte)0xFF, (byte)0x51]);
            switch (round % 5)
            {
                case 0:
                    for (var i = 0; i < 1 + random.Next(4); i++)
                        input[random.Next(input.Length)] ^= (byte)(1 << random.Next(8));
                    break;
                case 1:
                    length = random.Next(input.Length);
                    break;
                case 2:
                    // A byte of the main header: a size, a style, a quantization.
                    input[codestream + random.Next(Math.Min(input.Length - codestream, 120))] = (byte)random.Next(256);
                    break;
                case 3:
                    // A byte before the codestream: a box of a JP2 file, the start of a codestream.
                    input[random.Next(Math.Max(codestream, 4))] = (byte)random.Next(256);
                    break;
                default:
                    // A declared size: the grid's, its offset's or the tile's.
                    BinaryPrimitives.WriteInt32BigEndian(input.AsSpan(codestream + 8 + random.Next(8) * 4), random.Next());
                    break;
            }

            var clock = Stopwatch.StartNew();
            try
            {
                Jpeg2000Decoder.Decode(input.AsMemory(0, length), 1 << 24, Deadline(clock, TimeSpan.FromSeconds(5)));
                decoded++;
            }
            catch (ImageDecodeException)
            {
                // A typed error is one of the two ends a damaged input may come to.
            }

            clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(6), $"round {round}");
        }

        decoded.Should().BeGreaterThan(0);
    }

    private static void AssertSamples(Jpeg2000Image image, string input)
    {
        var (channels, lossless) = Jpeg2000References.Decoded(input);
        // A lossless reference is the image coded; a lossy one is OpenJPEG's floating-point decode, a level away at most.
        var tolerance = lossless ? 0 : 1;
        image.Components.Should().HaveCount(channels.Length, input);
        for (var c = 0; c < channels.Length; c++)
        {
            var component = image.Components[c];
            var reference = channels[c];
            (component.Width, component.Height).Should().Be((reference.Width, reference.Height), $"{input}: component {c}");
            ((1 << component.Precision) - 1).Should().Be(reference.MaxValue, $"{input}: component {c}");
            var worst = 0;
            for (var y = 0; y < reference.Height; y++)
            {
                var row = component.Row(y);
                for (var x = 0; x < reference.Width; x++)
                    worst = Math.Max(worst, Math.Abs(row[x] - reference.Samples[y * reference.Width + x]));
            }

            worst.Should().BeLessThanOrEqualTo(tolerance, $"{input}: component {c}");
        }
    }

    private static Action Deadline(Stopwatch clock, TimeSpan limit) => () =>
    {
        if (clock.Elapsed > limit)
            throw new ImageDecodeException("JPEG 2000: past the deadline.");
    };
}
