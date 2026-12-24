using Pragmatic.Documents.Model;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Documents.Pdf.Tests;

/// <summary>
/// The PDF side of the rule the DOCX renderer follows: an image that resolves to nothing fails the render instead of
/// leaving the page without it, and an image the DOCX renderer resolves, the PDF renderer resolves too. A data: URI
/// is one: the native engine could not read it and failed, the managed one draws it, as DOCX does.
/// </summary>
public class AnImageThePdfCannotFindTests
{
    private static DocumentModel WithImage(string source)
        => new DocumentBuilder().Page(p => p.Image(source, width: 20, height: 20)).Build();

    [Fact]
    public void Render_ResourceNameNotAmongTheResources_Throws()
    {
        var resources = new PdfResources { ["logo"] = Pragmatic.Imaging.QrCode.GeneratePng("x", moduleSize: 2, margin: 1) };

        var act = () => PdfRenderer.Render(WithImage("resource:missing"), resources);

        act.Should().Throw<PdfRenderException>();
    }

    [Fact]
    public void Render_DataUri_DrawsTheImage()
    {
        var png = Pragmatic.Imaging.QrCode.GeneratePng("x", moduleSize: 2, margin: 1);

        var pdf = PdfRenderer.Render(WithImage("data:image/png;base64," + Convert.ToBase64String(png)));

        System.Text.Encoding.Latin1.GetString(pdf).Should().Contain("/Subtype /Image");
    }

    [Fact]
    public void Render_DataUriNotBase64_Throws()
    {
        var act = () => PdfRenderer.Render(WithImage("data:image/png;base64,not*base64"));

        act.Should().Throw<PdfRenderException>();
    }

    [Fact]
    public void Render_ResourceNamePresent_ProducesAPdf()
    {
        var resources = new PdfResources { ["logo"] = Pragmatic.Imaging.QrCode.GeneratePng("x", moduleSize: 2, margin: 1) };

        var pdf = PdfRenderer.Render(WithImage("resource:logo"), resources);

        System.Text.Encoding.ASCII.GetString(pdf[..4]).Should().Be("%PDF");
    }
}
