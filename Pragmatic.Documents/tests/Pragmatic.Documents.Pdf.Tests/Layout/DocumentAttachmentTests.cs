using System.Text;
using Pragmatic.Documents.Model;
using Pragmatic.Pdf;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Documents.Pdf.Tests.Layout;

/// <summary>
///     Attachments the model carries are embedded as the render option's are: listed by name, read back by PdfPig with their
///     bytes, associated with the document with their relationship, type and description; and refused, before anything is
///     written, where a profile forbids them or they lack what a viewer needs.
/// </summary>
public class DocumentAttachmentTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
    private static readonly byte[] Xml = Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><invoice><total>12.00</total></invoice>");
    private static readonly byte[] Csv = Encoding.UTF8.GetBytes("item,amount\nwidgets,12\n");

    private static readonly DocumentAttachment Invoice = new()
    {
        FileName = "factur-x.xml", Content = Xml, MimeType = "text/xml", Description = "Invoice data", Relationship = AttachmentRelationship.Data,
        Modified = new DateTimeOffset(2026, 12, 30, 8, 0, 0, TimeSpan.Zero),
    };

    private static DocumentModel WithAttachments(params DocumentAttachment[] attachments)
    {
        var builder = new DocumentBuilder().Title("Invoice").Language("en-GB");
        foreach (var attachment in attachments)
            builder.Attach(attachment);
        return builder.Page(p => p.Heading("Invoice 42", 1)).Build();
    }

    private static PdfRenderOptions Options(PdfConformance conformance = PdfConformance.None) => new() { Now = Noon, PreferPackagedFonts = true, Conformance = conformance };

    [Fact]
    public void The_model_s_attachments_are_embedded_and_read_back_by_pdfpig()
    {
        var pdf = PdfRenderer.Render(WithAttachments(Invoice), options: Options(PdfConformance.PdfA3b));

        using (var pig = UglyToad.PdfPig.PdfDocument.Open(pdf))
        {
            Assert.True(pig.Advanced.TryGetEmbeddedFiles(out var embedded));
            var file = Assert.Single(embedded);
            Assert.Equal("factur-x.xml", file.Name);
            Assert.Equal(Xml, file.Bytes.ToArray());
        }

        var reader = PdfDocumentReader.Open(pdf);
        var associated = reader.Get<PdfArray>(reader.Catalog, "AF")!;
        Assert.Equal(1, associated.Count);
        var specification = Assert.IsType<PdfDictionary>(reader.Resolve(associated[0]));
        Assert.Equal("Data", reader.Get<PdfName>(specification, "AFRelationship")!.Value);
        Assert.Equal("Invoice data", Encoding.ASCII.GetString(reader.Get<PdfString>(specification, "Desc")!.Bytes.Span));
        var stream = Assert.IsType<PdfStream>(reader.Resolve(reader.Get<PdfDictionary>(specification, "EF")!["F"]));
        Assert.Equal("text/xml", reader.Get<PdfName>(stream, "Subtype")!.Value);
        Assert.Equal("D:20261230080000Z", Encoding.ASCII.GetString(reader.Get<PdfString>(reader.Get<PdfDictionary>(stream, "Params"), "ModDate")!.Bytes.Span));
    }

    [Fact]
    public void The_model_s_attachments_and_the_render_option_s_are_embedded_together()
    {
        var source = new PdfAttachment { FileName = "source.csv", Content = Csv, MimeType = "text/csv" };
        var pdf = PdfRenderer.Render(WithAttachments(Invoice), options: Options() with { Attachments = [source] });

        using var pig = UglyToad.PdfPig.PdfDocument.Open(pdf);
        Assert.True(pig.Advanced.TryGetEmbeddedFiles(out var embedded));
        Assert.Equal(["factur-x.xml", "source.csv"], embedded.Select(f => f.Name));
    }

    [Fact]
    public void What_a_model_attachment_lacks_or_a_profile_forbids_is_refused_before_anything_is_written()
    {
        AssertRefused(WithAttachments(Invoice), Options(PdfConformance.PdfA2b), "PDF/A-3b");
        AssertRefused(WithAttachments(Invoice with { FileName = "" }), Options(), "file name");
        AssertRefused(WithAttachments(Invoice with { MimeType = "" }), Options(), "MIME type");
        AssertRefused(WithAttachments(Invoice with { Content = null! }), Options(), "no content");
        AssertRefused(WithAttachments(Invoice with { Relationship = (AttachmentRelationship)9 }), Options(), "relationship");
        AssertRefused(WithAttachments(Invoice) with { Attachments = [null!] }, Options(), "is null");
    }

    private static void AssertRefused(DocumentModel model, PdfRenderOptions options, string reason)
    {
        using var output = new MemoryStream();
        var error = Assert.Throws<PdfRenderException>(() => PdfRenderer.RenderTo(output, model, options: options));
        Assert.Contains(reason, error.Message, StringComparison.Ordinal);
        Assert.Equal(0, output.Length);
    }
}
