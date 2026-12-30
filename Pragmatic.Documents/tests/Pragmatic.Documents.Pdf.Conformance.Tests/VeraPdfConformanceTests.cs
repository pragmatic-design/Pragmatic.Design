using Pragmatic.Pdf;
using Xunit;

namespace Pragmatic.Documents.Pdf.Conformance.Tests;

/// <summary>
///     The rich sample rendered at each accessible level and validated by veraPDF against that level's profile: the file is
///     compliant, with every failed rule in the message when it is not.
/// </summary>
public class VeraPdfConformanceTests(VeraPdfFixture veraPdf) : IClassFixture<VeraPdfFixture>
{
    [Theory]
    [InlineData(PdfConformance.PdfUA1, "ua1")]
    [InlineData(PdfConformance.PdfA2a, "2a")]
    [InlineData(PdfConformance.PdfA2u, "2u")]
    [InlineData(PdfConformance.PdfA3a, "3a")]
    [InlineData(PdfConformance.PdfA3u, "3u")]
    public async Task The_rich_sample_is_compliant(PdfConformance conformance, string flavour)
    {
        var pdf = PdfRenderer.Render(RichSample.Build(), RichSample.Resources, new PdfRenderOptions { PreferPackagedFonts = true, Conformance = conformance });

        var report = await veraPdf.ValidateAsync(pdf, flavour);

        Assert.True(report.IsCompliant, report.ToString());
        Assert.Empty(report.FailedRules);
    }
}
