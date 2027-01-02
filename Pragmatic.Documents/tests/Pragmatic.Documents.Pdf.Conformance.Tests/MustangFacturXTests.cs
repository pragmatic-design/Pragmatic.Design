using System.Xml.Linq;
using Xunit;

namespace Pragmatic.Documents.Pdf.Conformance.Tests;

/// <summary>
///     A Factur-X invoice rendered here, validated by Mustang as a whole: the PDF/A-3 file, the XMP's <c>fx</c> schema against
///     the attachment, and the EN 16931 XML against its schema and schematron.
/// </summary>
public class MustangFacturXTests(MustangFixture mustang) : IClassFixture<MustangFixture>
{
    [Fact]
    public async Task An_en16931_invoice_is_valid()
    {
        var pdf = PdfRenderer.Render(InvoiceSample.Build(), options: InvoiceSample.Options());

        var (exitCode, report) = await mustang.ValidateAsync(pdf);

        Assert.True(exitCode == 0, report);
        Assert.Equal("valid", Status(report));
    }

    /// <summary>The control: the same invoice with a grand total its lines do not add up to, which the schematron rejects.</summary>
    [Fact]
    public async Task An_invoice_whose_totals_do_not_add_up_is_invalid()
    {
        var xml = System.Text.Encoding.UTF8.GetString(InvoiceSample.Xml)
            .Replace("<ram:GrandTotalAmount>122.00</ram:GrandTotalAmount>", "<ram:GrandTotalAmount>999.00</ram:GrandTotalAmount>", StringComparison.Ordinal);
        var options = InvoiceSample.Options() with { FacturX = InvoiceSample.Options().FacturX! with { Xml = System.Text.Encoding.UTF8.GetBytes(xml) } };
        var pdf = PdfRenderer.Render(InvoiceSample.Build(), options: options);

        var (_, report) = await mustang.ValidateAsync(pdf);

        Assert.Equal("invalid", Status(report));
    }

    private static string? Status(string report)
    {
        var start = report.IndexOf("<validation", StringComparison.Ordinal);
        var end = report.LastIndexOf("</validation>", StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, report);
        return XDocument.Parse(report[start..(end + "</validation>".Length)]).Root!.Element("summary")?.Attribute("status")?.Value;
    }
}
