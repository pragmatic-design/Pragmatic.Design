namespace Pragmatic.Imaging.Codecs.Tests.Svg;

/// <summary>
///     The tests of the suite's <c>structure</c> directory: groups, nested viewports, <c>use</c> and <c>symbol</c>,
///     <c>switch</c>, transforms, style sheets and the <c>style</c> attribute.
/// </summary>
public class EachStructureTestDrawsAsItsReferenceTests
{
    public static TheoryData<string> Tests() => SvgFiles.Of("structure");

    [Theory]
    [MemberData(nameof(Tests))]
    public void A_test_draws_as_its_reference(string name) => SvgFiles.AssertDrawsAsItsReference(name, EachSvgTestDrawsAsItsReferenceTests.Thresholds);
}
