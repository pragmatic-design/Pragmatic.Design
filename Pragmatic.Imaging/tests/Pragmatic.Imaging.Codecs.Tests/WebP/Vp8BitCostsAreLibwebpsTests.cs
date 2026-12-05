using Pragmatic.Imaging.Codecs.WebP;

namespace Pragmatic.Imaging.Codecs.Tests.WebP;

/// <summary>
///     The cost of a bit is libwebp's (<c>VP8EntropyCost</c>, <c>src/dsp/cost.c</c>), not a rounded logarithm: the
///     mode decisions weigh these costs against distortion, so the same table makes the encoders comparable. The
///     values asserted are libwebp's own, taken from where it states them, not from our table.
/// </summary>
public sealed class Vp8BitCostsAreLibwebpsTests
{
    [Fact]
    public void Bit_OfAZeroAt145_IsTheCostLibwebpStartsAnIntra4DecisionFrom()
    {
        // src/enc/quant_enc.c, PickBestIntra4: "'211' is the value of VP8BitCost(0, 145)".
        Assert.Equal(211, Vp8Costs.Bit(0, 145));
        Assert.Equal(211, Vp8Costs.SubblocksFlag);
    }

    [Theory]
    [InlineData(Vp8Modes.Dc, 663)]
    [InlineData(Vp8Modes.Tm, 919)]
    [InlineData(Vp8Modes.V, 872)]
    [InlineData(Vp8Modes.H, 919)]
    public void Luma16Mode_IsLibwebpsFixedCost(int mode, int libwebp)
    {
        // src/enc/cost_enc.c, VP8FixedCostsI16 = {663, 919, 872, 919} in libwebp's order DC, TM, V, H; the values
        // include the bit that selects a 16 x 16 mode, as ours do.
        Assert.Equal(libwebp, Vp8Costs.Luma16Mode(mode));
    }

    [Fact]
    public void Bit_AtAnEvenProbability_CostsOneBitEitherWay()
    {
        Assert.Equal(256, Vp8Costs.Bit(0, 128));
        Assert.Equal(256, Vp8Costs.Bit(1, 128));
    }
}
