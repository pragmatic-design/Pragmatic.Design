using Pragmatic.Imaging.Codecs.Av1.Decoding;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Av1;

/// <summary>
///     Each loop filter leaves every 8-bit reference as libaom's leaves it, sample for sample: the frame after the
///     deblocking filter, after CDEF, after superres and after loop restoration, which libaom wrote decoding the same bytes
///     (<see cref="Av1Stages" />). Each stage starts from the managed frame of the stage before, so a difference is the
///     stage's own.
/// </summary>
public class Av1LoopFiltersMatchLibaomTests
{
    public static TheoryData<string> References() => Av1Stages.EightBit();

    [Theory]
    [MemberData(nameof(References))]
    public void The_frame_after_the_deblocking_filter_is_libaoms(string name)
    {
        var decoder = Av1FrameDecoder.Reconstruct(Av1References.Obus(name), new Av1SyntaxLines());

        decoder.Deblock();

        Av1Stages.FirstDifference(decoder.Picture, Av1Stages.Expected(name, Av1Stages.Deblocked)).Should().BeNull();
    }

    [Theory]
    [MemberData(nameof(References))]
    public void The_frame_after_cdef_is_libaoms(string name)
    {
        var decoder = Av1FrameDecoder.Reconstruct(Av1References.Obus(name), new Av1SyntaxLines());
        decoder.Deblock();

        decoder.Cdef();

        Av1Stages.FirstDifference(decoder.Picture, Av1Stages.Expected(name, Av1Stages.Cdef)).Should().BeNull();
    }

    [Theory]
    [MemberData(nameof(References))]
    public void The_frame_after_superres_is_libaoms(string name)
    {
        var decoder = Av1FrameDecoder.Reconstruct(Av1References.Obus(name), new Av1SyntaxLines());
        decoder.Deblock();
        decoder.Cdef();

        decoder.Superres();

        Av1Stages.FirstDifference(decoder.Picture, Av1Stages.Expected(name, Av1Stages.Upscaled)).Should().BeNull();
    }

    [Theory]
    [MemberData(nameof(References))]
    public void The_frame_after_loop_restoration_is_libaoms(string name)
    {
        var decoder = Av1FrameDecoder.Reconstruct(Av1References.Obus(name), new Av1SyntaxLines());
        decoder.Deblock();
        decoder.Cdef();
        decoder.Superres();

        decoder.Restore();

        Av1Stages.FirstDifference(decoder.Picture, Av1Stages.Expected(name, Av1Stages.Filtered)).Should().BeNull();
    }
}
