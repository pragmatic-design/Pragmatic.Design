using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Redaction;
using static Pragmatic.Pdf.Tests.Redaction.RedactionFiles;

namespace Pragmatic.Pdf.Tests.Redaction;

/// <summary>
///     The acceptance of redaction on <see cref="RedactionFixture" />: after it nothing inside an area can be extracted, by our
///     reader or by PdfPig; the text outside the areas is as it was; the page drawing the shared form keeps it; and the check
///     that reads the result back fails where a redaction was left incomplete.
/// </summary>
public class RedactionAcceptanceTests
{
    private static string Letters(string text) => string.Concat(text.Where(char.IsLetter));

    private static string Digits(string text) => string.Concat(text.Where(char.IsAsciiDigit));

    private static string[] PigPages(byte[] pdf)
    {
        using var pig = UglyToad.PdfPig.PdfDocument.Open(pdf);
        return [.. pig.GetPages().Select(p => string.Concat(p.Letters.Select(l => l.Value)))];
    }

    private static (PdfDocument Document, byte[] Before, byte[] After, PdfRedactionReport Report) Redacted()
    {
        var before = RedactionFixture.File();
        var document = Open(before);
        Ok(document.MarkRedactions(RedactionFixture.Areas(document)));
        var report = Applied(document.ApplyRedactions());
        return (document, before, Ok(document.Save()), report);
    }

    [Fact]
    public void The_committed_fixture_is_the_file_the_fixture_writes()
    {
        // Fixtures/redaction-acceptance.pdf is what the container suite redacts for PyMuPDF to read: it must not drift from
        // the file these tests build. On a change, the new file is written beside the test binaries to be copied over.
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "redaction-acceptance.pdf");
        var committed = File.Exists(path) ? File.ReadAllBytes(path) : [];
        var written = RedactionFixture.File();
        if (committed.AsSpan().SequenceEqual(written))
            return;
        var received = Path.Combine(AppContext.BaseDirectory, "redaction-acceptance.received.pdf");
        File.WriteAllBytes(received, written);
        Assert.Fail($"Fixtures/redaction-acceptance.pdf is not what RedactionFixture writes: copy {received} over it.");
    }

    [Fact]
    public void The_fixture_holds_every_secret_before_the_redaction()
    {
        // The control case: were the digits not there to begin with, their absence afterwards would prove nothing.
        var pages = PigPages(RedactionFixture.File());

        Assert.Equal("1234565678779090", Digits(pages[0])); // 1234, 56, 5678, 77, then the form's 9090
        Assert.Equal("2468", Digits(pages[1]));
        Assert.Equal("9090", Digits(pages[2]));
    }

    [Fact]
    public void Nothing_inside_an_area_is_left_for_our_reader_or_pdfpig()
    {
        var (document, _, after, report) = Redacted();

        var pig = PigPages(after);
        Assert.Equal("", Digits(pig[0]));
        Assert.Equal("", Digits(pig[1]));
        Assert.Equal("", Digits(Characters(document, 1)));
        Assert.Equal("", Digits(Characters(document, 2)));
        Assert.Equal(2, report.ImagesRedacted);
        Assert.Equal(1, report.Fields);
        Assert.DoesNotContain("4111111111111111", AllText(after), StringComparison.Ordinal);
    }

    [Fact]
    public void The_text_outside_the_areas_is_as_it_was()
    {
        var (document, before, after, _) = Redacted();

        var pigBefore = PigPages(before);
        var pigAfter = PigPages(after);
        for (var page = 0; page < 3; page++)
            Assert.Equal(Letters(pigBefore[page]), Letters(pigAfter[page]));
        Assert.Equal(Letters(Characters(Open(before), 1)), Letters(Characters(document, 1)));
    }

    [Fact]
    public void The_page_drawing_the_shared_form_keeps_it()
    {
        var (document, _, after, report) = Redacted();

        Assert.Equal("9090", Digits(PigPages(after)[2]));
        Assert.Equal("SHARED9090FORM", Characters(document, 3));
        Assert.Equal(1, report.Forms);
    }

    [Fact]
    public void The_pixels_under_the_areas_are_the_fill_and_the_rest_as_they_were()
    {
        var (document, _, _, _) = Redacted();

        var images = Ok(document.ExtractImages(1));
        Assert.Equal(2, images.Count);
        foreach (var image in images)
        {
            Assert.True(image.ToPixels().TryGetValue(out var pixels));
            using (pixels)
            {
                var tolerance = image.Filter == "DCTDecode" ? 24 : 0;
                Assert.True(pixels.Pixels[(10 * 20 + 18) * 4] <= tolerance, "a pixel under the area is black"); // right half
                Assert.True(pixels.Pixels[(10 * 20 + 2) * 4 + 1] >= 100 || pixels.Pixels[(10 * 20 + 2) * 4 + 2] >= 100, "a pixel outside keeps its colour");
            }
        }
    }

    [Fact]
    public void The_read_back_check_fails_on_an_incomplete_redaction()
    {
        // Applied without the page 2 areas, then checked against all of them: the check finds page 2's digits, and
        // nothing on page 1, whose areas were applied.
        var before = RedactionFixture.File();
        var document = Open(before);
        var areas = RedactionFixture.Areas(document);
        Ok(document.MarkRedactions([.. areas.Where(a => a.Page == 1)]));
        Applied(document.ApplyRedactions());

        var leftovers = RedactionVerifier.Check(PdfDocumentReader.Open(Ok(document.Save())), areas, removeHiddenLayers: false);

        Assert.Equal(4, leftovers.Count);
        Assert.All(leftovers, l => Assert.StartsWith("page 2: the glyph", l, StringComparison.Ordinal));
    }
}
