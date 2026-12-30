using System.Text.Json;
using Pragmatic.Documents.Pdf.Tests.Parity;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Pdf;
using Pragmatic.Testing.Assertions;
using Pragmatic.Testing.Visual;
using Xunit.Abstractions;

namespace Pragmatic.Documents.Pdf.Tests.MuPdf;

/// <summary>
///     Every page of the reference set, one document for each group of <c>DocumentModel</c> nodes, drawn by Pragmatic.Pdf's
///     rasterizer within an SSIM of luma of <see cref="MuPdfReferences.MinimumSsim" /> of MuPDF's drawing of the same bytes,
///     at the same resolution.
/// </summary>
public sealed class TheRasterizerDrawsTheReferenceSetAsMuPdfDoesTests(ITestOutputHelper output)
{
    public static TheoryData<string> Documents() => [.. ReferenceDocuments.All.Select(d => d.Name)];

    [Theory]
    [MemberData(nameof(Documents))]
    public void Every_page_is_within_the_bound_of_MuPDFs_drawing(string name)
    {
        var pdf = File.ReadAllBytes(Path.Combine(MuPdfReferences.Directory, name + ".pdf"));
        var document = PdfDocument.Open(pdf).Value;
        document.PageCount.Should().Be(Pages(name), $"MuPDF drew {name} on as many pages");
        var options = new PdfPageRenderOptions { Dpi = MuPdfReferences.Dpi };
        for (var page = 1; page <= document.PageCount; page++)
        {
            using var reference = PngDecoder.Decode(File.ReadAllBytes(Path.Combine(MuPdfReferences.Directory, MuPdfReferences.PageFile(name, page))));
            using var drawn = document.RenderPage(page, options).Value;
            (drawn.Width, drawn.Height).Should().Be((reference.Width, reference.Height), $"page {page} of {name} is the size MuPDF drew it");

            var actual = new RgbaImage(drawn.Width, drawn.Height, drawn.Pixels.ToArray());
            var expected = new RgbaImage(reference.Width, reference.Height, reference.Pixels.ToArray());
            var artefact = $"mupdf-{name}-page-{page}";
            output.WriteLine($"{name} page {page}: SSIM {Ssim.Luma(actual, expected):F4}");
            VisualComparison.AssertSimilar(actual, expected, new VisualThresholds { MinSsimLuma = MuPdfReferences.MinimumSsim }, artefact);
        }
    }

    private static int Pages(string name)
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(MuPdfReferences.Directory, ReferenceManifest.FileName)));
        return manifest.RootElement.GetProperty("references").GetProperty(name + ".pdf").GetProperty("pages").GetInt32();
    }
}
