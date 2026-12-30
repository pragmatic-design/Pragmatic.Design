using System.Text;
using System.Xml.Linq;
using Pragmatic.Documents.Model;
using Pragmatic.Pdf;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Documents.Pdf.Tests.Layout;

/// <summary>
///     PDF/UA-1 (ISO 14289-1): the file states the part it claims in the <c>pdfuaid</c> schema, and what the standard needs
///     of the document and the engine cannot supply is refused before anything is written, naming what is missing: a title, a
///     language, an alternative text on every image, wherever the image sits.
/// </summary>
public class AccessibilityTests
{
    private static readonly XNamespace PdfUAId = "http://www.aiim.org/pdfua/ns/id/";

    private static readonly PdfRenderOptions UA = new()
    {
        Now = new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero), PreferPackagedFonts = true, Conformance = PdfConformance.PdfUA1,
    };

    private static PdfResources Png => new() { ["png"] = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "interlaced.png")) };

    private static DocumentModel WithImage(string? alt, bool framed = false) => new DocumentBuilder().Title("Accessible").Language("en-GB").Page(p =>
    {
        p.Heading("Figures", 1);
        DocumentNode image = new ImageNode { Source = "resource:png", Width = 30, Alt = alt };
        p.Add(framed ? new ContainerNode { Children = [image] } : image);
    }).Build();

    [Fact]
    public void A_pdfua_file_states_part_one_in_the_pdfuaid_schema_and_shows_its_title()
    {
        var pdf = PdfRenderer.Render(WithImage("A test pattern"), Png, UA);

        var reader = PdfDocumentReader.Open(pdf);
        var xmp = XDocument.Parse(Encoding.UTF8.GetString(Assert.IsType<PdfStream>(reader.Resolve(reader.Catalog["Metadata"])).Decode().Span));
        Assert.Equal("1", xmp.Descendants(PdfUAId + "part").Single().Value);
        Assert.True(reader.Get<PdfDictionary>(reader.Catalog, "ViewerPreferences")?["DisplayDocTitle"] is PdfBoolean { Value: true });
        Assert.Equal("en-GB", Encoding.ASCII.GetString(reader.Get<PdfString>(reader.Catalog, "Lang")!.Bytes.Span));
    }

    [Fact]
    public void Without_pdfua_the_file_claims_no_part_of_it()
    {
        var reader = PdfDocumentReader.Open(PdfRenderer.Render(WithImage(null), Png, UA with { Conformance = PdfConformance.PdfA2a }));

        var xmp = Encoding.UTF8.GetString(Assert.IsType<PdfStream>(reader.Resolve(reader.Catalog["Metadata"])).Decode().Span);
        Assert.DoesNotContain("pdfuaid", xmp, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_image_without_alternative_text_is_refused_by_name(bool framed)
    {
        var error = Assert.Throws<PdfRenderException>(() => PdfRenderer.Render(WithImage(null, framed), Png, UA));

        Assert.Contains("'resource:png'", error.Message, StringComparison.Ordinal);
        Assert.Contains("alternative text", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_whitespace_alternative_text_is_none()
        => Assert.Throws<PdfRenderException>(() => PdfRenderer.Render(WithImage("  "), Png, UA));

    [Fact]
    public void A_document_without_a_title_or_a_language_is_refused()
    {
        var model = WithImage("A test pattern");

        Assert.Contains("title", Assert.Throws<PdfRenderException>(() => PdfRenderer.Render(model with { Title = null }, Png, UA)).Message, StringComparison.Ordinal);
        Assert.Contains("language", Assert.Throws<PdfRenderException>(() => PdfRenderer.Render(model with { Language = null }, Png, UA)).Message, StringComparison.Ordinal);
        using var output = new MemoryStream();
        Assert.Throws<PdfRenderException>(() => PdfRenderer.RenderTo(output, model with { Title = null }, Png, UA));
        Assert.Equal(0, output.Length); // refused before anything is written
    }

    [Fact]
    public void Outside_pdfua_an_image_without_alternative_text_is_drawn()
        => Assert.NotEmpty(PdfRenderer.Render(WithImage(null), Png, UA with { Conformance = PdfConformance.None }));
}
