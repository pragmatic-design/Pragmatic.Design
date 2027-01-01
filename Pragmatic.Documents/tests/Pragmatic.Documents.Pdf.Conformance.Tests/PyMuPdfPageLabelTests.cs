using Pragmatic.Documents.Model;
using Xunit;

namespace Pragmatic.Documents.Pdf.Conformance.Tests;

/// <summary>
///     The page labels a rendered document declares, read back as labels by PyMuPDF (MuPDF) in the pinned image: what a viewer
///     shows in place of the page number, section by section.
/// </summary>
[Collection(PyHankoCollection.Name)]
public class PyMuPdfPageLabelTests(PyHankoFixture pyHanko)
{
    [Fact]
    public async Task A_viewer_reads_each_section_s_labels()
    {
        var model = new DocumentBuilder()
            .Page(p => p.Label(PageLabelStyle.LowerRoman).Text("Preface").PageBreak().Text("Preface, continued"))
            .Page(p => p.Text("Chapter one").PageBreak().Text("Chapter one, continued"))
            .Page(p => p.Label(PageLabelStyle.Decimal).Text("Body"))
            .Page(p => p.Label(PageLabelStyle.UpperAlpha, "Annex ", 2).Text("Annex").PageBreak().Text("Annex, continued"))
            .Page(p => p.Label(PageLabelStyle.None, "Cover").Text("Back cover"))
            .Build();
        var pdf = PdfRenderer.Render(model, options: new PdfRenderOptions { Now = new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero) });

        var read = await pyHanko.ExtractionAsync("labels", ["{file.pdf}"], ("file.pdf", pdf));
        var labels = read.GetProperty("labels").EnumerateArray().Select(l => l.GetString()).ToList();

        // The second section sets none, so it continues the first's roman numbering.
        Assert.Equal(["i", "ii", "iii", "iv", "1", "Annex B", "Annex C", "Cover"], labels);
    }
}
