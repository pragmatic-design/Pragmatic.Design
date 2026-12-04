namespace Pragmatic.Imaging.Codecs.Tests.Svg;

/// <summary>
///     The tests of the suite's <c>text</c> directory, in Noto Sans, the font the package carries: <c>text</c> and
///     <c>tspan</c>, their positions, rotations and white space, anchors, font sizes and weights, letter and word spacing,
///     and kerning.
/// </summary>
public class EachTextTestDrawsAsItsReferenceTests
{
    public static TheoryData<string> Tests() => SvgFiles.Of("text");

    [Theory]
    [MemberData(nameof(Tests))]
    public void A_test_draws_as_its_reference(string name) => SvgFiles.AssertDrawsAsItsReference(name, EachSvgTestDrawsAsItsReferenceTests.Thresholds);
}
