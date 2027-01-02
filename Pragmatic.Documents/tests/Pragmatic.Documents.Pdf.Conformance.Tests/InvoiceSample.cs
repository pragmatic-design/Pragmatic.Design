using Pragmatic.Documents.Model;
using Pragmatic.Pdf;

namespace Pragmatic.Documents.Pdf.Conformance.Tests;

/// <summary>An invoice a person reads, rendered with its EN 16931 XML attached as Factur-X.</summary>
internal static class InvoiceSample
{
    public static byte[] Xml => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "en16931-invoice.xml"));

    public static DocumentModel Build() => new DocumentBuilder()
        .Title("Invoice INV-2026-042")
        .Author("Example Seller SRL")
        .Language("en-GB")
        .CreatedDate(new DateTimeOffset(2026, 12, 27, 12, 0, 0, TimeSpan.Zero))
        .Page(p =>
        {
            p.Heading("Invoice INV-2026-042", 1);
            p.Paragraph(new TextNode { Content = "Example Seller SRL, Via Roma 1, 20100 Milano, IT12345678901" });
            p.Paragraph(new TextNode { Content = "To Example Buyer GmbH, Hauptstrasse 1, 10115 Berlin, DE123456789" });
            p.Table(t => t.Column(80).Column(30).HeaderRow("Item", "Amount").Row("Widget × 10", "100.00").Row("VAT 22%", "22.00").Row("Total due", "122.00"));
        })
        .Build();

    public static PdfRenderOptions Options() => new()
    {
        PreferPackagedFonts = true,
        Conformance = PdfConformance.PdfA3b,
        FacturX = new PdfFacturX { Xml = Xml, Profile = PdfFacturXProfile.EN16931 },
    };
}
