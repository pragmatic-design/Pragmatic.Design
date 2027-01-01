using System.Globalization;
using System.Text.RegularExpressions;
using Pragmatic.Pdf;
using Xunit;

namespace Pragmatic.Documents.Pdf.Conformance.Tests;

/// <summary>
///     Redaction checked by PyMuPDF (MuPDF) in the pinned image, a reader that shares no code with this library: on the
///     acceptance fixture, whose secrets are all digits, MuPDF finds no digit on the redacted pages, the same letters as in
///     the original file, and the page that draws the shared form still with its digits.
/// </summary>
[Collection(PyHankoCollection.Name)]
public class PyMuPdfRedactionTests(PyHankoFixture pyHanko)
{
    private static byte[] Fixture() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "redaction-acceptance.pdf"));

    [Fact]
    public async Task Pymupdf_finds_nothing_inside_the_areas_and_the_rest_as_it_was()
    {
        var before = Fixture();
        var document = PdfDocument.Open(before).Value;
        var found = document.FindRedactions(new PdfRedactionSearch { Pattern = new Regex(@"\d+"), Pages = [1, 2] }).Value;
        // The images' right halves and the field, where RedactionFixture in Pragmatic.Pdf.Tests places them.
        PdfRedactionArea[] drawn =
        [
            new(1, new PdfRectangle(150, 300, 200, 400)),
            new(1, new PdfRectangle(350, 300, 400, 400)),
            new(1, new PdfRectangle(100, 200, 300, 220)),
        ];
        Assert.True(document.MarkRedactions([.. found, .. drawn]).IsSuccess);
        var applied = document.ApplyRedactions();
        Assert.True(applied.IsSuccess, applied.IsFailure ? applied.Error.Reason : null);
        var after = document.Save().Value;

        for (var page = 1; page <= 3; page++)
        {
            var original = await Characters(before, page);
            var redacted = await Characters(after, page);
            Assert.Equal(Letters(original), Letters(redacted));
            Assert.Equal(page == 3 ? "9090" : "", Digits(redacted));
            Assert.NotEqual("", Digits(original)); // the control: every page held digits to begin with
        }
    }

    private async Task<string> Characters(byte[] pdf, int page)
    {
        var read = await pyHanko.ExtractionAsync("chars", ["{file.pdf}", page.ToString(CultureInfo.InvariantCulture)], ("file.pdf", pdf));
        return string.Concat(read.GetProperty("chars").EnumerateArray().Select(c => c.GetProperty("c").GetString()));
    }

    private static string Letters(string text) => string.Concat(text.Where(char.IsLetter));

    private static string Digits(string text) => string.Concat(text.Where(char.IsAsciiDigit));
}
