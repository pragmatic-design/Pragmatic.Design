namespace Pragmatic.Imaging.Codecs.Tests.Svg;

/// <summary>
///     The tests of the suite's <c>paint-servers</c> directory, its patterns left out: linear and radial gradients, their
///     units, transforms, spread, focal point and the attributes and stops they take from the gradients they refer to,
///     and the stops' offsets, colours and opacity.
/// </summary>
public class EachPaintServersTestDrawsAsItsReferenceTests
{
    public static TheoryData<string> Tests() => SvgFiles.Of("paint-servers");

    [Theory]
    [MemberData(nameof(Tests))]
    public void A_test_draws_as_its_reference(string name) => SvgFiles.AssertDrawsAsItsReference(name, EachSvgTestDrawsAsItsReferenceTests.Thresholds);
}
