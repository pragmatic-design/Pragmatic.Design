using Pragmatic.Documents.Model;
using Pragmatic.Pdf;
using Xunit;

namespace Pragmatic.Documents.Pdf.Conformance.Tests;

/// <summary>
///     The parts of PDF/A that preserve the appearance, from the oldest to the newest, and a Factur-X invoice, each rendered
///     here and validated by veraPDF against its profile.
/// </summary>
public class VeraPdfArchiveTests(VeraPdfFixture veraPdf) : IClassFixture<VeraPdfFixture>
{
    [Theory]
    [InlineData(PdfConformance.PdfA1b, "1b")]
    [InlineData(PdfConformance.PdfA2b, "2b")]
    [InlineData(PdfConformance.PdfA4, "4")]
    public async Task The_rich_sample_is_compliant(PdfConformance conformance, string flavour)
    {
        var pdf = PdfRenderer.Render(RichSample.Build(), RichSample.OpaqueResources, new PdfRenderOptions { PreferPackagedFonts = true, Conformance = conformance });

        var report = await veraPdf.ValidateAsync(pdf, flavour);

        Assert.True(report.IsCompliant, report.ToString());
    }

    [Fact]
    public async Task A_factur_x_invoice_is_compliant_with_pdfa_3b()
    {
        var pdf = PdfRenderer.Render(InvoiceSample.Build(), options: InvoiceSample.Options());

        var report = await veraPdf.ValidateAsync(pdf, "3b");

        Assert.True(report.IsCompliant, report.ToString());
    }
}
