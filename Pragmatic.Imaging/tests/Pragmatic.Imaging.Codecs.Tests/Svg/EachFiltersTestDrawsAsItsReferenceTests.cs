namespace Pragmatic.Imaging.Codecs.Tests.Svg;

/// <summary>
///     The tests of the suite's <c>filters</c> directory that use no primitive but <c>feGaussianBlur</c>: the blur and its
///     standard deviations, the filter region and its units, the primitive units, the colour space, the inputs the source
///     graphic, its alpha and an earlier result, a filter with a clip path or a mask, and references that name no filter.
/// </summary>
public class EachFiltersTestDrawsAsItsReferenceTests
{
    public static TheoryData<string> Tests() => SvgFiles.Of("filters");

    [Theory]
    [MemberData(nameof(Tests))]
    public void A_test_draws_as_its_reference(string name) => SvgFiles.AssertDrawsAsItsReference(name, EachSvgTestDrawsAsItsReferenceTests.Thresholds);
}
