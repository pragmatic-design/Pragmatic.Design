using System.Buffers.Binary;
using System.Text;
using System.Xml.Linq;
using Pragmatic.Documents.Model;
using Pragmatic.Pdf;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Documents.Pdf.Tests.Layout;

/// <summary>
///     PDF/A and attachments on render: the file carries what the profile demands (an output intent with an sRGB profile, the
///     <c>pdfaid</c> schema in XMP, a CIDSet in every font, printable annotations), the files embedded are listed and read
///     back by PdfPig, and what a profile forbids is refused before anything is written.
/// </summary>
public class ArchiveTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);
    private static readonly XNamespace PdfAId = "http://www.aiim.org/pdfa/ns/id/";
    private static readonly byte[] Xml = Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><invoice><total>12.00</total></invoice>");
    private static readonly byte[] Csv = Encoding.UTF8.GetBytes("item,amount\nwidgets,12\n");

    private static readonly PdfAttachment Invoice = new()
    {
        FileName = "factur-x.xml", Content = Xml, MimeType = "text/xml", Description = "Invoice data", Relationship = PdfAttachmentRelationship.Data,
    };

    private static readonly PdfAttachment Source = new() { FileName = "source.csv", Content = Csv, MimeType = "text/csv", Relationship = PdfAttachmentRelationship.Source };

    /// <summary>A minimal JPEG header naming four components: a CMYK image as the image reader sees it.</summary>
    private static readonly byte[] CmykJpeg = [0xFF, 0xD8, 0xFF, 0xC0, 0x00, 0x11, 0x08, 0x00, 0x10, 0x00, 0x10, 0x04, 0x01, 0x11, 0x00, 0x02, 0x11, 0x00, 0x03, 0x11, 0x00, 0x04, 0x11, 0x00, 0xFF, 0xD9];

    private static PdfRenderOptions Options(PdfConformance conformance, params PdfAttachment[] attachments)
        => new() { Now = Noon, PreferPackagedFonts = true, Conformance = conformance, Attachments = attachments };

    /// <summary>Text in two weights, a link, a table, an image with transparency, a QR code: most of what the engine draws.</summary>
    private static DocumentModel Rich() => new DocumentBuilder().Title("Archival").Author("Pragmatic").Page(p =>
    {
        p.Heading("Introduction", 1);
        p.Paragraph(new TextNode { Content = "Plain, " }, new TextNode { Content = "bold", Style = new NodeStyle { FontWeight = FontWeight.Bold } },
            new TextNode { Content = " and a " }, new HyperlinkNode { Href = "https://example.test", Children = [new TextNode { Content = "link" }] });
        p.Table(t => t.Column(40).Column(40).HeaderRow("A", "B").Row("1", "2"));
        p.Image("resource:png", width: 30);
        p.Barcode("https://example.test/42", BarcodeType.QrCode);
    }).Build() with { Language = "en-GB", CreatedDate = Noon };

    private static PdfResources Png => new() { ["png"] = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "interlaced.png")) };

    [Theory]
    [InlineData(PdfConformance.PdfA2b, "2", "B")]
    [InlineData(PdfConformance.PdfA3b, "3", "B")]
    [InlineData(PdfConformance.PdfA2u, "2", "U")]
    [InlineData(PdfConformance.PdfA3u, "3", "U")]
    [InlineData(PdfConformance.PdfA2a, "2", "A")]
    [InlineData(PdfConformance.PdfA3a, "3", "A")]
    public void A_pdfa_file_carries_the_output_intent_the_pdfaid_schema_cidsets_and_printable_annotations(PdfConformance conformance, string part, string level)
    {
        var pdf = PdfRenderer.Render(Rich(), Png, Options(conformance));

        using (var pig = UglyToad.PdfPig.PdfDocument.Open(pdf))
        {
            Assert.True(pig.TryGetXmpMetadata(out var xmp), "no XMP packet");
            var xml = xmp.GetXDocument();
            Assert.Equal(part, xml.Descendants(PdfAId + "part").Single().Value);
            Assert.Equal(level, xml.Descendants(PdfAId + "conformance").Single().Value);
        }

        var reader = PdfDocumentReader.Open(pdf);
        var intents = reader.Get<PdfArray>(reader.Catalog, "OutputIntents");
        Assert.Equal(1, intents?.Count);
        var intent = Assert.IsType<PdfDictionary>(reader.Resolve(intents![0]));
        Assert.Equal("GTS_PDFA1", reader.Get<PdfName>(intent, "S")?.Value);
        var profile = Assert.IsType<PdfStream>(reader.Resolve(intent["DestOutputProfile"]));
        var icc = profile.Decode().Span;
        Assert.Equal("acsp", Encoding.ASCII.GetString(icc.Slice(36, 4))); // the ICC signature
        Assert.Equal(icc.Length, BinaryPrimitives.ReadInt32BigEndian(icc)); // the size the header states
        Assert.Equal("RGB ", Encoding.ASCII.GetString(icc.Slice(16, 4)));
        Assert.Equal(3, reader.Get<PdfNumber>(profile, "N")!.Value);
        Assert.Null(Assert.IsType<PdfStream>(reader.Resolve(reader.Catalog["Metadata"]))["Filter"]); // XMP readable without decoding

        var page = reader.Pages[0].Dictionary;
        var annotations = reader.Get<PdfArray>(page, "Annots");
        Assert.NotNull(annotations);
        for (var i = 0; i < annotations.Count; i++)
            Assert.Equal(4, reader.Get<PdfNumber>(reader.Resolve(annotations[i]) as PdfDictionary, "F")!.Value);

        var fonts = reader.Get<PdfDictionary>(reader.Resolve(reader.Pages[0].Attribute("Resources")) as PdfDictionary, "Font")!;
        Assert.True(fonts.Count >= 2, "a regular and a bold font");
        foreach (var (_, value) in fonts.Entries)
        {
            var descendant = reader.Resolve(reader.Get<PdfArray>(reader.Resolve(value) as PdfDictionary, "DescendantFonts")![0]) as PdfDictionary;
            var descriptor = reader.Get<PdfDictionary>(descendant, "FontDescriptor");
            Assert.IsType<PdfStream>(reader.Resolve(descriptor!["CIDSet"]));
        }
    }

    [Fact]
    public void Without_a_conformance_the_file_states_none()
    {
        var reader = PdfDocumentReader.Open(PdfRenderer.Render(Rich(), Png, Options(PdfConformance.None)));

        Assert.Null(reader.Catalog["OutputIntents"]);
        var xmp = Encoding.UTF8.GetString(Assert.IsType<PdfStream>(reader.Resolve(reader.Catalog["Metadata"])).Decode().Span);
        Assert.DoesNotContain("pdfaid", xmp, StringComparison.Ordinal);
    }

    [Fact]
    public void Attachments_rendered_with_the_document_are_listed_in_name_order_and_read_back_by_pdfpig()
    {
        var model = new DocumentBuilder().Title("Invoice").Page(p => p.Heading("Invoice 42", 1)).Build();
        var pdf = PdfRenderer.Render(model, options: Options(PdfConformance.PdfA3b, Source, Invoice));

        using (var pig = UglyToad.PdfPig.PdfDocument.Open(pdf))
        {
            Assert.True(pig.Advanced.TryGetEmbeddedFiles(out var embedded));
            Assert.Equal(["factur-x.xml", "source.csv"], embedded.Select(f => f.Name));
            Assert.Equal(Xml, embedded[0].Bytes.ToArray());
            Assert.Equal(Csv, embedded[1].Bytes.ToArray());
        }

        var reader = PdfDocumentReader.Open(pdf);
        var associated = reader.Get<PdfArray>(reader.Catalog, "AF")!;
        Assert.Equal(2, associated.Count);
        var relationships = Enumerable.Range(0, 2).Select(i => reader.Get<PdfName>(reader.Resolve(associated[i]) as PdfDictionary, "AFRelationship")!.Value);
        Assert.Equal(["Source", "Data"], relationships);
        var stream = Assert.IsType<PdfStream>(reader.Resolve(reader.Get<PdfDictionary>(reader.Resolve(associated[1]) as PdfDictionary, "EF")!["F"]));
        Assert.Equal("D:20261227120000Z", Encoding.ASCII.GetString(reader.Get<PdfString>(reader.Get<PdfDictionary>(stream, "Params"), "ModDate")!.Bytes.Span));
    }

    [Fact]
    public void A_name_given_twice_is_listed_once_with_the_later_file()
    {
        var model = new DocumentBuilder().Page(p => p.Heading("Twice", 1)).Build();
        var pdf = PdfRenderer.Render(model, options: Options(PdfConformance.None, Invoice, Invoice with { Content = Csv }));

        using (var pig = UglyToad.PdfPig.PdfDocument.Open(pdf))
        {
            Assert.True(pig.Advanced.TryGetEmbeddedFiles(out var embedded));
            Assert.Equal(Csv, Assert.Single(embedded).Bytes.ToArray());
        }

        // PdfPig keeps one file per name whatever the tree holds: the tree itself must hold one key and its value.
        var reader = PdfDocumentReader.Open(pdf);
        var tree = reader.Get<PdfDictionary>(reader.Get<PdfDictionary>(reader.Catalog, "Names"), "EmbeddedFiles");
        Assert.Equal(2, reader.Get<PdfArray>(tree, "Names")!.Count);
    }

    [Fact]
    public void A_cmyk_image_is_refused_under_pdfa_and_drawn_without_it()
    {
        var model = new DocumentBuilder().Page(p => p.Image("resource:cmyk", width: 20)).Build();
        var resources = new PdfResources { ["cmyk"] = CmykJpeg };

        var error = Assert.Throws<PdfRenderException>(() => PdfRenderer.Render(model, resources, Options(PdfConformance.PdfA2b)));
        Assert.Contains("CMYK", error.Message, StringComparison.Ordinal);
        Assert.NotEmpty(PdfRenderer.Render(model, resources, Options(PdfConformance.None)));
    }

    [Fact]
    public void What_a_profile_forbids_is_refused_before_anything_is_written()
    {
        var model = new DocumentBuilder().Page(p => p.Heading("Refused", 1)).Build();
        var encrypted = Options(PdfConformance.PdfA3b) with { Encryption = new PdfEncryption { OwnerPassword = "owner" } };

        Assert.Contains("encrypted", Assert.Throws<PdfRenderException>(() => PdfRenderer.Render(model, options: encrypted)).Message, StringComparison.Ordinal);
        Assert.Contains("PDF/A-3b", Assert.Throws<PdfRenderException>(() => PdfRenderer.Render(model, options: Options(PdfConformance.PdfA2b, Invoice))).Message, StringComparison.Ordinal);
        Assert.Throws<PdfRenderException>(() => PdfRenderer.Render(model, options: Options(PdfConformance.None, Invoice with { FileName = "" })));
        Assert.Throws<PdfRenderException>(() => PdfRenderer.Render(model, options: Options((PdfConformance)99)));

        using var output = new MemoryStream();
        Assert.Throws<PdfRenderException>(() => PdfRenderer.RenderTo(output, model, options: encrypted));
        Assert.Equal(0, output.Length);
    }
}
