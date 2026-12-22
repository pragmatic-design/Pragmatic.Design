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
    public static TheoryData<string> References() => Av1Stages.EightBit();

    [Theory]
    [MemberData(nameof(References))]
    public void The_frame_before_the_loop_filters_is_libaoms(string name)
    {
        var picture = Av1SyntaxDecoder.Reconstruct(Av1References.Obus(name), new Av1SyntaxLines());

        Av1Stages.FirstDifference(picture, Av1Stages.Expected(name, Av1Stages.Recon)).Should().BeNull();
    }

    [Theory]
    [InlineData("astronaut-422-10bit.obu")]
    [InlineData("coffee-420-12bit.obu")]
    public void A_deeper_stream_is_refused_rather_than_reconstructed_as_8_bits(string name)
    {
        Assert.Throws<ImageDecodeException>(() => Av1SyntaxDecoder.Reconstruct(Av1References.Obus(name), new Av1SyntaxLines()));
    }
}
