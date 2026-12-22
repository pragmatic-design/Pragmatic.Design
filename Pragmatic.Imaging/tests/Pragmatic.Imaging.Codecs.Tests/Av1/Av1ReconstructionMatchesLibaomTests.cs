using System.IO.Compression;
using Pragmatic.Imaging.Codecs.Av1.Decoding;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Av1;

/// <summary>
///     The managed decoder reconstructs each 8-bit reference as libaom does, sample for sample: the frame before its loop
///     filters, which libaom wrote to <c>*.recon.gz</c> decoding the same bytes. The 10- and 12-bit references wait for
///     high bit depth reconstruction, which this decoder does not do yet.
/// </summary>
public class Av1ReconstructionMatchesLibaomTests
{
    public static TheoryData<string> References()
    {
        var names = new TheoryData<string>();
        foreach (var name in Av1References.All())
        {
            if (Av1ObuReader.Read(Av1References.Obus(name)).Sequence.BitDepth == 8)
                names.Add(name);
        }

        return names;
    }

    [Theory]
    [MemberData(nameof(References))]
    public void The_frame_before_the_loop_filters_is_libaoms(string name)
    {
        var expected = Recon(name);

        var picture = Av1SyntaxDecoder.Reconstruct(Av1References.Obus(name), new Av1SyntaxLines());

        var length = 0;
        for (var plane = 0; plane < picture.Planes; plane++)
            length += picture.Width[plane] * picture.Height[plane];
        expected.Length.Should().Be(length);
        FirstDifference(picture, expected).Should().BeNull();
    }

    [Theory]
    [InlineData("astronaut-422-10bit.obu")]
    [InlineData("coffee-420-12bit.obu")]
    public void A_deeper_stream_is_refused_rather_than_reconstructed_as_8_bits(string name)
    {
        Assert.Throws<ImageDecodeException>(() => Av1SyntaxDecoder.Reconstruct(Av1References.Obus(name), new Av1SyntaxLines()));
    }

    /// <summary>The first sample that differs, with its plane and place, and how many differ in all.</summary>
    private static string? FirstDifference(Av1Frame picture, byte[] expected)
    {
        string? first = null;
        var differing = 0;
        var at = 0;
        for (var plane = 0; plane < picture.Planes; plane++)
        for (var y = 0; y < picture.Height[plane]; y++)
        for (var x = 0; x < picture.Width[plane]; x++, at++)
        {
            var managed = picture.Samples[plane][y * picture.Stride[plane] + x];
            if (managed == expected[at])
                continue;
            differing++;
            first ??= $"plane {plane} at ({x}, {y}): libaom {expected[at]}, managed {managed}";
        }

        return first is null ? null : $"{first}; {differing} samples differ";
    }

    private static byte[] Recon(string name)
    {
        using var stream = new GZipStream(File.OpenRead(Path.Combine(Av1References.Directory, name + ".recon.gz")), CompressionMode.Decompress);
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}
