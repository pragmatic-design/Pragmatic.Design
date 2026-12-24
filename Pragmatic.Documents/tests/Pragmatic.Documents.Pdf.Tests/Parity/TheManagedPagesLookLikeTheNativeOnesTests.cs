using Pragmatic.Testing.Assertions;
using Pragmatic.Testing.Visual;
using Xunit.Abstractions;

namespace Pragmatic.Documents.Pdf.Tests.Parity;

/// <summary>
///     Every page of the reference set, rendered by the managed engine, looks like the page the native engine
///     rendered from the same document: both rasterised by PDFium, an independent renderer, at the same
///     resolution, and held to an SSIM of luma. The managed render uses the packaged Noto Sans, the font the
///     native engine embedded, so the comparison is on the same glyphs on every machine.
/// </summary>
public sealed class TheManagedPagesLookLikeTheNativeOnesTests(ITestOutputHelper output)
{
    private const int DotsPerInch = 72;

    private static readonly PdfRenderOptions Managed = new() { PreferPackagedFonts = true };

    public static TheoryData<string> Documents() => [.. ReferenceDocuments.All.Select(d => d.Name)];

    [Theory]
    [MemberData(nameof(Documents))]
    public void EveryPage_IsWithinTheBoundOfTheNativePage(string name)
    {
        var document = ReferenceDocuments.All.Single(d => d.Name == name);
        var native = File.ReadAllBytes(Path.Combine(TheNativeReferencesAreForTheseDocumentsTests.Directory, document.FileName));
        var managed = PdfRenderer.Render(document.Model, document.Resources, Managed);

        var pages = PdfPageRasterizer.PageCount(native);
        PdfPageRasterizer.PageCount(managed).Should().Be(pages, $"the native engine laid {name} out on {pages} pages");
        var bound = NativeParity.Bound(name);
        for (var page = 0; page < pages; page++)
        {
            var expected = PdfPageRasterizer.Render(native, page, DotsPerInch);
            var actual = PdfPageRasterizer.Render(managed, page, DotsPerInch);
            (actual.Width, actual.Height).Should().Be((expected.Width, expected.Height), $"page {page + 1} of {name} has the native page's size");

            var artefact = $"native-parity-{name}-page-{page + 1}";
            var ssim = Ssim.Luma(actual, expected);
            output.WriteLine($"{name} page {page + 1}: SSIM {ssim:F4}, bound {bound:F2}");
            // A page under the stated bound is a listed difference: its images are written whether or not it holds.
            if (ssim < NativeParity.Stated)
                VisualArtefacts.Write(artefact, actual, expected);
            VisualComparison.AssertSimilar(actual, expected, new VisualThresholds { MinSsimLuma = bound }, artefact);
        }
    }
}
