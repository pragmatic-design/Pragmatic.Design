namespace Pragmatic.Imaging.Codecs.Tests.Svg;

/// <summary>
///     The tests of the suite's <c>masking</c> directory, text and images left out: clip paths, their units, transforms,
///     rules and children, a clip path clipped in its turn, masks of luminance and of alpha, their regions and units, a mask
///     masked in its turn, and the references that come back to themselves.
/// </summary>
public class EachMaskingTestDrawsAsItsReferenceTests
{
    public static TheoryData<string> Tests() => SvgFiles.Of("masking");

    [Theory]
    [MemberData(nameof(Tests))]
    public void A_test_draws_as_its_reference(string name) => SvgFiles.AssertDrawsAsItsReference(name, EachSvgTestDrawsAsItsReferenceTests.Thresholds);
}
