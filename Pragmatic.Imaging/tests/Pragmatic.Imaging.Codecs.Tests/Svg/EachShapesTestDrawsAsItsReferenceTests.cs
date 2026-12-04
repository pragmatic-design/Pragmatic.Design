namespace Pragmatic.Imaging.Codecs.Tests.Svg;

/// <summary>The tests of the suite's <c>shapes</c> directory: rectangles, circles, ellipses, lines, polylines, polygons and path data.</summary>
public class EachShapesTestDrawsAsItsReferenceTests
{
    public static TheoryData<string> Tests() => SvgFiles.Of("shapes");

    [Theory]
    [MemberData(nameof(Tests))]
    public void A_test_draws_as_its_reference(string name) => SvgFiles.AssertDrawsAsItsReference(name, EachSvgTestDrawsAsItsReferenceTests.Thresholds);
}
