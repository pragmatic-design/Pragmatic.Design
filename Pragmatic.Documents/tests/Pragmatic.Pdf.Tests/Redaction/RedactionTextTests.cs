using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Redaction;
using static Pragmatic.Pdf.Tests.Redaction.RedactionFiles;

namespace Pragmatic.Pdf.Tests.Redaction;

/// <summary>
///     Text under an area leaves the file: the glyphs' codes are taken out of the show operators, the text after them keeps
///     its place, and what a page says about the text elsewhere (replacement text, the structure tree) goes with them.
/// </summary>
public class RedactionTextTests
{
    // Courier at 10 points: every glyph 6 points wide, from y = 700 - 1.57 to 700 + 6.29.
    private static byte[] Courier(string content, int rotate = 0) => Build(writer =>
        Page(writer, new PdfDictionary().Set("Font", new PdfDictionary().Set("F1", Font(writer, "Courier"))), content, rotate));

    private static PdfRectangle Columns(int from, int to, double y = 700) => new(100 + from * 6, y - 5, 100 + to * 6, y + 12);

    [Fact]
    public void The_glyphs_an_area_covers_leave_the_file_and_the_rest_keep_their_place()
    {
        var document = Open(Courier("BT /F1 10 Tf 100 700 Td (Name: JOHN SMITH, tel 555) Tj ET"));
        var before = Ok(document.ExtractPageText(1)).Characters.Single(c => c.Text == "t");

        // The area ends a point into the comma, a sixth of its width: short of the fifth that takes a glyph.
        var report = Redact(document, new PdfRedactionArea(1, new PdfRectangle(136, 695, 197, 712)));

        Assert.Equal("Name:,tel555", Characters(document, 1));
        Assert.Equal(10, report.Glyphs); // JOHN, SMITH, and the space between them
        var after = Ok(document.ExtractPageText(1)).Characters.Single(c => c.Text == "t");
        Assert.Equal(before.Box.Left, after.Box.Left, 3);
        Assert.False(document.CanSaveIncrementally);
    }

    [Fact]
    public void A_kerned_array_keeps_its_adjustments_and_the_glyphs_after_the_area()
    {
        var document = Open(Courier("BT /F1 10 Tf 100 700 Td [(SE) -200 (CRET) -300 (X)] TJ ET"));
        var before = Ok(document.ExtractPageText(1)).Characters.Single(c => c.Text == "X");

        // SE ends at 112, the -200 moves 2 points on: CRET runs from 114 to 138.
        Redact(document, new PdfRedactionArea(1, new PdfRectangle(114, 695, 138, 712)));

        Assert.Equal("SEX", Characters(document, 1));
        Assert.Equal(before.Box.Left, Ok(document.ExtractPageText(1)).Characters.Single(c => c.Text == "X").Box.Left, 3);
    }

    [Theory]
    [InlineData("BT /F1 10 Tf 14 TL 100 714 Td (first) Tj (SECRET) ' (after) Tj ET", "firstafter")]
    [InlineData("BT /F1 10 Tf 14 TL 100 714 Td (first) Tj 1 0.5 (SECRET) \" (after) Tj ET", "firstafter")]
    public void The_quote_operators_keep_the_line_they_move_to(string content, string expected)
    {
        var document = Open(Courier(content));
        var before = Ok(document.ExtractPageText(1)).Characters.First(c => c.Text == "a");

        Redact(document, new PdfRedactionArea(1, Columns(0, 6)));

        Assert.Equal(expected, Characters(document, 1));
        var after = Ok(document.ExtractPageText(1)).Characters.First(c => c.Text == "a");
        Assert.Equal((before.Box.Left, before.Box.Bottom), (after.Box.Left, after.Box.Bottom));
    }

    [Fact]
    public void Replacement_text_around_a_removed_glyph_goes_too()
    {
        var document = Open(Courier("/Span <</ActualText (SECRET) /Lang (en)>> BDC BT /F1 10 Tf 100 700 Td (SECRET) Tj ET EMC BT /F1 10 Tf 100 600 Td (kept) Tj ET"));

        Redact(document, new PdfRedactionArea(1, Columns(0, 6)));

        var text = Ok(document.ExtractText());
        Assert.DoesNotContain("SECRET", text, StringComparison.Ordinal);
        Assert.Contains("kept", text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_form_drawn_on_another_page_too_keeps_its_text_there()
    {
        var pdf = Build(writer =>
        {
            var font = Font(writer, "Courier");
            var form = Form(writer, font, "BT /F1 10 Tf 100 700 Td (SHARED SECRET) Tj ET");
            var resources = new PdfDictionary().Set("XObject", new PdfDictionary().Set("X1", form));
            Page(writer, resources, "/X1 Do");
            Page(writer, resources, "/X1 Do");
        });
        var document = Open(pdf);

        var report = Redact(document, new PdfRedactionArea(1, Columns(7, 13)));

        Assert.Equal("SHARED", Characters(document, 1));
        Assert.Equal("SHAREDSECRET", Characters(document, 2));
        Assert.Equal(1, report.Forms);
    }

    [Fact]
    public void A_form_drawn_once_leaves_the_file_with_the_text_the_area_took()
    {
        // The copy replaces it in the page's resources: were the original still named there, its text would stay in the file.
        var pdf = Build(writer =>
        {
            var form = Form(writer, Font(writer, "Courier"), "BT /F1 10 Tf 100 700 Td (PUBLIC HIDDEN) Tj ET");
            Page(writer, new PdfDictionary().Set("XObject", new PdfDictionary().Set("X1", form)), "/X1 Do");
        });
        var document = Open(pdf);

        Redact(document, new PdfRedactionArea(1, Columns(7, 13)));

        Assert.Equal("PUBLIC", Characters(document, 1));
        var all = AllText(Ok(document.Save()));
        Assert.DoesNotContain("HIDDEN", all, StringComparison.Ordinal);
        Assert.DoesNotContain("48494444454E", all, StringComparison.OrdinalIgnoreCase); // nor written as hex
        Assert.Contains("5055424C4943", all, StringComparison.OrdinalIgnoreCase); // what is kept is there, as hex
    }

    [Fact]
    public void A_page_inheriting_its_resources_is_redacted_and_checked_with_them()
    {
        // The font is in the page tree's node, not the page: were it not found, each code would be measured half an em wide
        // and the area would take the wrong glyphs.
        using var output = new MemoryStream();
        using (var file = new Pragmatic.Pdf.Writing.PdfFileWriter(output))
        {
            var font = file.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", "Type1").Set("BaseFont", "Courier"));
            var tree = file.Allocate();
            var content = file.WriteStream(new PdfDictionary(), "BT /F1 10 Tf 100 700 Td (keep SECRET) Tj ET"u8, Pragmatic.Pdf.Writing.PdfCompression.None);
            var page = file.Write(new PdfDictionary().Set("Type", "Page").Set("Parent", tree).Set("Contents", content));
            file.Write(tree, new PdfDictionary().Set("Type", "Pages").Set("Kids", new PdfArray().Add(page)).Set("Count", 1)
                .Set("MediaBox", PdfArray.OfNumbers(0, 0, 612, 792))
                .Set("Resources", new PdfDictionary().Set("Font", new PdfDictionary().Set("F1", font))));
            file.Finish(file.Write(new PdfDictionary().Set("Type", "Catalog").Set("Pages", tree)), null);
        }

        var document = Open(output.ToArray());

        Redact(document, new PdfRedactionArea(1, Columns(5, 11)) { Fill = null });

        Assert.Equal("keep", Characters(document, 1));
    }

    [Fact]
    public void Text_on_a_rotated_page_is_found_and_removed_in_default_user_space()
    {
        var document = Open(Courier("BT /F1 10 Tf 100 700 Td (keep SECRET) Tj ET", rotate: 90));
        var area = Assert.Single(Ok(document.FindRedactions(new PdfRedactionSearch { Text = "SECRET", OverlayText = "X" })));

        Ok(document.MarkRedactions([area]));
        Applied(document.ApplyRedactions());

        // The overlay text is what the redaction meant to write; the secret is gone.
        Assert.Equal("keepX", Characters(document, 1));
    }

    [Fact]
    public void The_check_reports_what_a_redaction_would_have_removed()
    {
        // The check of the check: run on the file before any redaction, it finds the glyphs, the path and nothing else.
        var pdf = Courier("BT /F1 10 Tf 100 700 Td (SECRET kept) Tj ET 0 0 1 rg 110 600 10 10 re f");
        var reader = PdfDocumentReader.Open(pdf);

        var leftovers = RedactionVerifier.Check(reader,
            [new PdfRedactionArea(1, Columns(0, 6)), new PdfRedactionArea(1, new PdfRectangle(105, 595, 125, 615))], removeHiddenLayers: false);

        Assert.Equal(7, leftovers.Count);
        Assert.Equal(6, leftovers.Count(l => l.Contains("glyph", StringComparison.Ordinal)));
        Assert.Single(leftovers, l => l.Contains("path", StringComparison.Ordinal));
        Assert.All(leftovers, l => Assert.StartsWith("page 1: ", l, StringComparison.Ordinal));
    }
}
