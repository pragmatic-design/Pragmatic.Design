using Pragmatic.Testing.Assertions;
using Pragmatic.Testing.Visual;

namespace Pragmatic.Imaging.Codecs.Tests.Svg;

/// <summary>
///     The files copied from resvg's suite are each listed with their provenance, and there are as many as were copied:
///     the drawing itself is checked by <see cref="EachShapesTestDrawsAsItsReferenceTests" />,
///     <see cref="EachStructureTestDrawsAsItsReferenceTests" />, <see cref="EachPaintingTestDrawsAsItsReferenceTests" />,
///     <see cref="EachPaintServersTestDrawsAsItsReferenceTests" />, <see cref="EachMaskingTestDrawsAsItsReferenceTests" />,
///     <see cref="EachTextTestDrawsAsItsReferenceTests" /> and <see cref="EachFiltersTestDrawsAsItsReferenceTests" />,
///     one class to each of the suite's directories so they run side by side.
/// </summary>
/// <remarks>
///     Each test is held to <see cref="Thresholds" />, at half the reference's size, both images laid over white
///     (<see cref="SvgFiles.AssertDrawsAsItsReference" />). The edges of a shape are where a drawing and its reference
///     differ, by a pixel's antialiasing; a shape in the wrong place, of the wrong size, or missing, falls far below the
///     SSIM. The SSIM is of luma alone, and the suite's convention is green for right and red for wrong, which are
///     the same luma within one unit: the mean CIEDE2000 is what sees a shape of the wrong colour. Measured on the tests
///     copied here, it is at most 0.56, and the SSIM at least 0.9908; a green square turned red is about 46.
/// </remarks>
public class EachSvgTestDrawsAsItsReferenceTests
{
    internal static readonly VisualThresholds Thresholds = new() { MinSsimLuma = 0.99, MaxMeanDeltaE = 1 };

    [Fact]
    public void The_files_are_each_listed_with_their_provenance() => ReferenceManifest.AssertComplete(SvgFiles.Directory);

    [Theory]
    [InlineData("shapes", 130)]
    [InlineData("structure", 214)]
    [InlineData("painting", 166)]
    [InlineData("paint-servers", 112)]
    [InlineData("masking", 85)]
    [InlineData("text", 116)]
    [InlineData("filters", 43)]
    public void Every_test_copied_is_here(string category, int count) => SvgFiles.Of(category).Count.Should().Be(count);
}
