using Pragmatic.Documents.Model;
using Pragmatic.Documents.Pdf.Layout;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Tokens;

namespace Pragmatic.Documents.Pdf.Tests.Layout;

/// <summary>The document's metadata through an independent reader: the information dictionary, the language, the XMP packet.</summary>
public class MetadataTests
{
    private static readonly ManagedPdfRenderOptions Fixed = new() { Now = new DateTimeOffset(2026, 10, 18, 12, 0, 0, TimeSpan.Zero) };

    [Fact]
    public void The_information_dictionary_the_language_and_the_xmp_packet_carry_the_model_s_metadata()
    {
        var model = new DocumentBuilder()
            .Title("Quarterly <report> & more")
            .Author("Pragmatic")
            .Page(p => p.Paragraph(new TextNode { Content = "Body" }))
            .Build() with
        {
            Subject = "Shipments",
            Keywords = "pdf, managed",
            Language = "it-IT",
            CreatedDate = new DateTimeOffset(2026, 10, 18, 9, 30, 0, TimeSpan.FromHours(2)),
            Metadata = new Dictionary<string, string> { ["Department"] = "Logistics" },
        };

        using var document = PdfDocument.Open(ManagedPdfRenderer.Render(model, Fixed));
        Assert.Equal("Quarterly <report> & more", document.Information.Title);
        Assert.Equal("Pragmatic", document.Information.Author);
        Assert.Equal("Shipments", document.Information.Subject);
        Assert.Equal("pdf, managed", document.Information.Keywords);
        Assert.Equal("Pragmatic.Pdf (managed)", document.Information.Producer);
        Assert.Equal("D:20261018093000+02'00'", document.Information.CreationDate);
        var department = Assert.IsAssignableFrom<IDataToken<string>>(document.Information.DocumentInformationDictionary!.Data["Department"]);
        Assert.Equal("Logistics", department.Data);

        var language = Assert.IsAssignableFrom<IDataToken<string>>(document.Structure.Catalog.CatalogDictionary.Data["Lang"]);
        Assert.Equal("it-IT", language.Data);

        Assert.True(document.TryGetXmpMetadata(out var xmp), "no XMP packet");
        var xml = xmp.GetXDocument();
        System.Xml.Linq.XNamespace dc = "http://purl.org/dc/elements/1.1/";
        System.Xml.Linq.XNamespace xmpNs = "http://ns.adobe.com/xap/1.0/";
        Assert.Equal("Quarterly <report> & more", xml.Descendants(dc + "title").Single().Descendants().Last().Value);
        Assert.Equal("Pragmatic", xml.Descendants(dc + "creator").Single().Descendants().Last().Value);
        Assert.Equal("2026-10-18T09:30:00+02:00", xml.Descendants(xmpNs + "CreateDate").Single().Value);
    }
}
