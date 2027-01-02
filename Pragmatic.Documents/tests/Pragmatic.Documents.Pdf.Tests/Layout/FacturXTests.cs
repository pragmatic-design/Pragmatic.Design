using System.Text;
using System.Xml.Linq;
using Pragmatic.Documents.Model;
using Pragmatic.Pdf;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Documents.Pdf.Tests.Layout;

/// <summary>
///     A Factur-X invoice on render: the caller's XML attached as <c>factur-x.xml</c> with the relationship its profile has,
///     the <c>fx</c> schema and its extension schema in the XMP, and a guideline that is not the profile's refused.
/// </summary>
public class FacturXTests
{
    private static readonly XNamespace Fx = "urn:factur-x:pdfa:CrossIndustryDocument:invoice:1p0#";
    private static readonly XNamespace PdfaSchema = "http://www.aiim.org/pdfa/ns/schema#";

    internal static byte[] En16931Invoice => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "References", "FacturX", "en16931-invoice.xml"));

    internal static DocumentModel Invoice() => new DocumentBuilder().Title("Invoice INV-2026-042").Author("Example Seller SRL").Page(p =>
    {
        p.Heading("Invoice INV-2026-042", 1);
        p.Table(t => t.Column(80).Column(30).HeaderRow("Item", "Amount").Row("Widget × 10", "100.00").Row("VAT 22%", "22.00").Row("Total", "122.00"));
    }).Build() with { Language = "en-GB", CreatedDate = new DateTimeOffset(2026, 12, 27, 12, 0, 0, TimeSpan.Zero) };

    private static PdfRenderOptions Options(PdfFacturXProfile profile = PdfFacturXProfile.EN16931, byte[]? xml = null, PdfConformance conformance = PdfConformance.PdfA3b) => new()
    {
        PreferPackagedFonts = true, Conformance = conformance,
        FacturX = new PdfFacturX { Xml = xml ?? En16931Invoice, Profile = profile },
    };

    [Fact]
    public void The_xml_is_attached_as_the_alternative_and_declared_in_the_fx_schema()
    {
        var pdf = PdfRenderer.Render(Invoice(), options: Options());

        using (var pig = UglyToad.PdfPig.PdfDocument.Open(pdf))
        {
            Assert.True(pig.Advanced.TryGetEmbeddedFiles(out var embedded));
            var file = Assert.Single(embedded);
            Assert.Equal("factur-x.xml", file.Name);
            Assert.Equal(En16931Invoice, file.Bytes.ToArray());
        }

        var reader = PdfDocumentReader.Open(pdf);
        var specification = reader.Resolve(Assert.IsType<PdfArray>(reader.Get<PdfArray>(reader.Catalog, "AF"))[0]) as PdfDictionary;
        Assert.Equal("Alternative", reader.Get<PdfName>(specification, "AFRelationship")!.Value);
        var stream = Assert.IsType<PdfStream>(reader.Resolve(reader.Get<PdfDictionary>(specification, "EF")!["F"]));
        Assert.Equal("text/xml", reader.Get<PdfName>(stream, "Subtype")!.Value);

        var xmp = XDocument.Parse(Encoding.UTF8.GetString(Assert.IsType<PdfStream>(reader.Resolve(reader.Catalog["Metadata"])).Decode().Span).TrimStart('﻿'));
        Assert.Equal("INVOICE", xmp.Descendants(Fx + "DocumentType").Single().Value);
        Assert.Equal("factur-x.xml", xmp.Descendants(Fx + "DocumentFileName").Single().Value);
        Assert.Equal("1.0", xmp.Descendants(Fx + "Version").Single().Value);
        Assert.Equal("EN 16931", xmp.Descendants(Fx + "ConformanceLevel").Single().Value);
        Assert.Equal(Fx.NamespaceName, xmp.Descendants(PdfaSchema + "namespaceURI").Single().Value);
        Assert.Equal("fx", xmp.Descendants(PdfaSchema + "prefix").Single().Value);
    }

    [Fact]
    public void A_minimum_invoice_is_attached_as_data()
    {
        var xml = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(En16931Invoice).Replace("urn:cen.eu:en16931:2017<", "urn:factur-x.eu:1p0:minimum<", StringComparison.Ordinal));
        var reader = PdfDocumentReader.Open(PdfRenderer.Render(Invoice(), options: Options(PdfFacturXProfile.Minimum, xml)));

        var specification = reader.Resolve(reader.Get<PdfArray>(reader.Catalog, "AF")![0]) as PdfDictionary;
        Assert.Equal("Data", reader.Get<PdfName>(specification, "AFRelationship")!.Value);
    }

    [Fact]
    public void What_is_not_a_factur_x_invoice_is_refused_before_anything_is_written()
    {
        var model = Invoice();

        Assert.Contains("'urn:cen.eu:en16931:2017'", Refusal(model, Options(PdfFacturXProfile.Extended)), StringComparison.Ordinal);
        Assert.Contains("PDF/A-3", Refusal(model, Options(conformance: PdfConformance.PdfA2b)), StringComparison.Ordinal);
        Assert.Contains("well-formed", Refusal(model, Options(xml: "<rsm:Cross"u8.ToArray())), StringComparison.Ordinal);
        Assert.Contains("well-formed", Refusal(model, Options(xml: "<?xml version=\"1.0\"?><!DOCTYPE x [<!ENTITY e \"e\">]><x>&e;</x>"u8.ToArray())), StringComparison.Ordinal);
        Assert.Contains("no guideline", Refusal(model, Options(xml: "<invoice/>"u8.ToArray())), StringComparison.Ordinal);
        Assert.Contains("empty", Refusal(model, Options(xml: [])), StringComparison.Ordinal);
        Assert.Contains("already named", Refusal(model, Options() with
        {
            Attachments = [new PdfAttachment { FileName = "factur-x.xml", Content = En16931Invoice, MimeType = "text/xml", Relationship = PdfAttachmentRelationship.Data }],
        }), StringComparison.Ordinal);
    }

    private static string Refusal(DocumentModel model, PdfRenderOptions options)
        => Assert.Throws<PdfRenderException>(() => PdfRenderer.Render(model, options: options)).Message;
}
