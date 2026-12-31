using Pragmatic.Pdf.Objects;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;
using static Pragmatic.Pdf.Tests.Extraction.TextExtractionTests;

namespace Pragmatic.Pdf.Tests.Extraction;

/// <summary>
///     The positioned extraction: each character with its box, font, size, colour and rendering mode, grouped into words and
///     lines; the standard 14 measured with their AFM metrics when the file gives no widths.
/// </summary>
public class PositionedTextTests
{
    [Fact]
    public void A_standard_font_without_widths_is_measured_with_its_afm_metrics()
    {
        // Helvetica's AFM: A is 667 wide, B 667, the ascender 718 and the descender -207, in thousandths of an em.
        var pdf = OnePage(file =>
        {
            var helvetica = file.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", "Type1").Set("BaseFont", "Helvetica"));
            return (new PdfDictionary().Set("F1", helvetica), "BT /F1 12 Tf 0.2 0.4 0.6 rg 72 700 Td (AB) Tj ET");
        });

        var page = Ok(Open(pdf).ExtractPageText(1));
        Assert.Equal(["A", "B"], page.Characters.Select(c => c.Text));
        var a = page.Characters[0];
        Assert.Equal(72, a.Box.Left, 3);
        Assert.Equal(72 + 0.667 * 12, a.Box.Right, 3);
        Assert.Equal(700 - 0.207 * 12, a.Box.Bottom, 3);
        Assert.Equal(700 + 0.718 * 12, a.Box.Top, 3);
        Assert.Equal(72 + 0.667 * 12, page.Characters[1].Box.Left, 3);
        Assert.Equal((72, 700), (a.OriginX, a.OriginY));
        Assert.Equal(12, a.FontSize, 6);
        Assert.Equal("Helvetica", a.FontName);
        Assert.Equal(new PdfColor(51, 102, 153), a.Color);
        Assert.Equal(PdfTextRenderingMode.Fill, a.RenderingMode);
        Assert.Equal("AB", Assert.Single(page.Words).Text);
        Assert.Equal("AB", Assert.Single(page.Lines).Text);
        Assert.Equal("AB", page.Text);
    }

    [Fact]
    public void Words_and_lines_have_the_boxes_of_their_characters()
    {
        var pdf = OnePage(file =>
        {
            var courier = file.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", "Type1").Set("BaseFont", "Courier"));
            return (new PdfDictionary().Set("F1", courier), "BT /F1 10 Tf 100 600 Td (to be) Tj 0 -12 Td 2 Tr (or not) Tj ET");
        });

        var page = Ok(Open(pdf).ExtractPageText(1));
        Assert.Equal(["to", "be", "or", "not"], page.Words.Select(w => w.Text));
        Assert.Equal(["to be", "or not"], page.Lines.Select(l => l.Text));
        Assert.Equal("to be\nor not", page.Text);

        // Courier: every glyph 600 wide, so "be" starts three advances in and ends five in.
        var be = page.Words[1];
        Assert.Equal(100 + 3 * 6, be.Box.Left, 3);
        Assert.Equal(100 + 5 * 6, be.Box.Right, 3);
        Assert.Equal(["b", "e"], page.Characters.Skip(be.FirstCharacter).Take(be.CharacterCount).Select(c => c.Text));
        var second = page.Lines[1];
        Assert.Equal(["or", "not"], page.Words.Skip(second.FirstWord).Take(second.WordCount).Select(w => w.Text));
        Assert.Equal(588 - 0.157 * 10, second.Box.Bottom, 3);
        Assert.All(page.Characters.Where(c => c.OriginY < 590), c => Assert.Equal(PdfTextRenderingMode.FillStroke, c.RenderingMode));
    }

    [Fact]
    public void A_two_column_page_written_row_by_row_reads_column_by_column_with_xy_cut()
    {
        // A title across the page, then two columns whose lines the producer wrote alternately, left then right.
        var pdf = OnePage(file =>
        {
            var times = file.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", "Type1").Set("BaseFont", "Times-Roman"));
            var content = new System.Text.StringBuilder("BT /F1 18 Tf 72 740 Td (The title) Tj ET\n");
            for (var row = 0; row < 4; row++)
            {
                var y = 700 - row * 14;
                content.Append($"BT /F1 11 Tf 72 {y} Td (left {row + 1}) Tj ET\n");
                content.Append($"BT /F1 11 Tf 320 {y} Td (right {row + 1}) Tj ET\n");
            }

            return (new PdfDictionary().Set("F1", times), content.ToString());
        });

        var document = Open(pdf);
        var content = Ok(document.ExtractPageText(1));
        Assert.Equal(["The title", "left 1", "right 1", "left 2"], content.Lines.Take(4).Select(l => l.Text));

        var columns = Ok(document.ExtractPageText(1, new PdfTextOptions { ReadingOrder = PdfReadingOrder.Columns }));
        Assert.Equal(
            ["The title", "left 1", "left 2", "left 3", "left 4", "right 1", "right 2", "right 3", "right 4"],
            columns.Lines.Select(l => l.Text));
        Assert.Equal(string.Join('\n', columns.Lines.Select(l => l.Text)), columns.Text);
        Assert.Equal(["left", "1"], columns.Words.Skip(columns.Lines[1].FirstWord).Take(columns.Lines[1].WordCount).Select(w => w.Text));
    }

    [Fact]
    public void Symbol_and_zapfdingbats_read_through_their_built_in_encodings_and_glyph_lists()
    {
        var pdf = OnePage(file =>
        {
            var symbol = file.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", "Type1").Set("BaseFont", "Symbol"));
            var dingbats = file.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", "Type1").Set("BaseFont", "ZapfDingbats"));
            var greek = file.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", "Type1").Set("BaseFont", "Helvetica")
                .Set("Encoding", new PdfDictionary().Set("Differences", new PdfArray().Add(65).Add(new PdfName("Gamma")).Add(new PdfName("arrowright")))));
            return (new PdfDictionary().Set("F1", symbol).Set("F2", dingbats).Set("F3", greek),
                "BT /F1 12 Tf 72 700 Td (abg) Tj /F2 12 Tf 0 -20 Td (34) Tj /F3 12 Tf 0 -20 Td (AB) Tj ET");
        });

        var page = Ok(Open(pdf).ExtractPageText(1));
        Assert.Equal(["αβγ", "✓✔", "Γ→"], page.Lines.Select(l => l.Text)); // a19 and a20 in the ZapfDingbats list
        // Symbol's AFM: alpha is 631 wide.
        Assert.Equal(0.631 * 12, page.Characters[0].Box.Width, 3);
    }

    [Fact]
    public void A_page_out_of_range_is_refused()
    {
        var document = Open(Sheets(2));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.ExtractPageText(3));
        Assert.Equal("Sheet 2 of A", Ok(document.ExtractPageText(2)).Text);
    }
}
