using Pragmatic.Documents.Model;
using Pragmatic.Documents.Pdf.Layout;
using Pragmatic.Imaging.Codecs.Fonts;
using System.Globalization;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Pragmatic.Documents.Pdf.Tests.Layout;

/// <summary>
///     The layout engine through an independent reader: a long table keeps every row and repeats its
///     header on every page, the footer counts the pages right, paragraphs wrap and break across pages,
///     and the same model gives the same bytes.
/// </summary>
public class LayoutTests
{
    private static readonly ManagedPdfRenderOptions Fixed = new() { Now = new DateTimeOffset(2026, 10, 18, 12, 0, 0, TimeSpan.Zero) };

    [Fact]
    public void A_long_table_keeps_every_row_repeats_its_header_and_numbers_its_pages()
    {
        const int rows = 1000;
        var model = Report(rows);

        var bytes = ManagedPdfRenderer.Render(model, Fixed);

        using var document = PdfDocument.Open(bytes);
        Assert.True(document.NumberOfPages > 10, $"{document.NumberOfPages} pages for {rows} rows");
        Assert.Equal("Shipped lines, Q3", document.Information.Title);

        // At 11 pt the SKU does not fit its 18 mm column and wraps inside the word, as Typst would: the row
        // is counted by its description, whose words do fit.
        var lines = new HashSet<int>();
        for (var p = 1; p <= document.NumberOfPages; p++)
        {
            var page = document.GetPage(p);
            foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(page.Text, @"Line item\s*(\d+)"))
                lines.Add(int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture));

            var words = page.GetWords().ToList();

            // The header row ("SKU", "Description") is on every page of the table.
            var top = words.Where(w => w.Text is "SKU" or "Description").ToList();
            Assert.True(top.Count >= 2, $"page {p} has no header row");

            // The footer reads "Page p of N".
            var footer = string.Join(" ", words.Where(w => w.BoundingBox.Bottom < 60).Select(w => w.Text));
            Assert.Equal($"Page {p} of {document.NumberOfPages}", footer);
        }

        Assert.Equal(rows, lines.Count);
        Assert.Contains(rows, lines);
    }

    [Fact]
    public void Paragraphs_wrap_within_the_margins_and_break_across_pages()
    {
        var sentence = string.Join(" ", Enumerable.Repeat("The quick brown fox jumps over the lazy dog.", 12));
        var builder = new DocumentBuilder().Title("Prose").Page(p =>
        {
            p.Heading("Prose", 1);
            for (var i = 0; i < 40; i++)
                p.Paragraph(new TextNode { Content = $"Paragraph {i + 1}. {sentence}" });
        });

        var bytes = ManagedPdfRenderer.Render(builder.Build(), Fixed);

        using var document = PdfDocument.Open(bytes);
        Assert.True(document.NumberOfPages >= 3, $"{document.NumberOfPages} pages");
        var contentLeft = 25 * 72 / 25.4;
        var contentRight = 595.276 - contentLeft;
        var seen = new HashSet<int>();
        for (var p = 1; p <= document.NumberOfPages; p++)
        {
            var page = document.GetPage(p);
            foreach (var word in page.GetWords())
            {
                Assert.True(word.BoundingBox.Left >= contentLeft - 0.5, $"'{word.Text}' starts at {word.BoundingBox.Left} on page {p}");
                Assert.True(word.BoundingBox.Right <= contentRight + 0.5, $"'{word.Text}' ends at {word.BoundingBox.Right} on page {p}");
                if (word.Text == "Paragraph")
                    seen.Add(p);
            }
        }

        var text = string.Concat(Enumerable.Range(1, document.NumberOfPages).Select(p => document.GetPage(p).Text));
        for (var i = 1; i <= 40; i++)
            Assert.Contains($"Paragraph {i}.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Styles_cascade_from_the_paragraph_to_its_runs_and_a_run_wins()
    {
        var model = new DocumentBuilder().Page(p => p.Add(new ParagraphNode
        {
            Style = new NodeStyle { FontFamily = "Noto Sans", Color = "#666" },
            Children =
            [
                new TextNode { Content = "Due " },
                new TextNode { Content = "today", Style = new NodeStyle { Color = "#C00000", FontWeight = FontWeight.Bold } },
            ],
        })).Build();

        var bytes = ManagedPdfRenderer.Render(model, Fixed);

        using var document = PdfDocument.Open(bytes);
        var letters = document.GetPage(1).Letters;
        var d = letters.First(l => l.Value == "D");
        var t = letters.First(l => l.Value == "t");
        Assert.Contains("NotoSans", d.FontName ?? "", StringComparison.Ordinal);
        Assert.Contains("NotoSans", t.FontName ?? "", StringComparison.Ordinal);
        Assert.Contains("Bold", t.FontName ?? "", StringComparison.Ordinal);
        Assert.DoesNotContain("Bold", d.FontName ?? "", StringComparison.Ordinal);
        Assert.Equal("Due today", document.GetPage(1).Text);
    }

    [Fact]
    public void Renders_with_no_font_on_the_machine_through_the_packaged_ones()
    {
        var options = Fixed with { Fonts = SystemFontCollection.Scan([], PackagedFonts.Faces) };
        var bytes = ManagedPdfRenderer.Render(Report(20), options);

        using var document = PdfDocument.Open(bytes);
        var fonts = document.GetPage(1).Letters.Select(l => l.FontName ?? "").Distinct().ToList();
        Assert.All(fonts, f => Assert.Contains("NotoSans", f, StringComparison.Ordinal));
        Assert.Contains(fonts, f => f.Contains("Bold", StringComparison.Ordinal)); // the header row
    }

    [Fact]
    public void Packaged_fonts_come_after_the_machine_s_unless_preferred()
    {
        var machine = SystemFontCollection.Current;
        var hasSystemSans = machine.Find("Segoe UI", source: FontSource.System) is not null || machine.Find("Arial", source: FontSource.System) is not null;

        var preferred = ManagedPdfRenderer.Render(Report(5), Fixed with { PreferPackagedFonts = true });
        using (var document = PdfDocument.Open(preferred))
            Assert.All(document.GetPage(1).Letters, l => Assert.Contains("NotoSans", l.FontName ?? "", StringComparison.Ordinal));

        if (!hasSystemSans)
            return; // a machine with no sans of its own renders through the packaged fonts either way

        var byDefault = ManagedPdfRenderer.Render(Report(5), Fixed);
        using (var document = PdfDocument.Open(byDefault))
            Assert.All(document.GetPage(1).Letters, l => Assert.DoesNotContain("NotoSans", l.FontName ?? "", StringComparison.Ordinal));
    }

    [Fact]
    public void The_same_model_gives_the_same_bytes()
    {
        var model = Report(50);
        Assert.Equal(ManagedPdfRenderer.Render(model, Fixed), ManagedPdfRenderer.Render(model, Fixed));
    }

    [Fact]
    public void A_row_taller_than_a_page_breaks_across_pages_with_every_line_kept()
    {
        var longText = string.Join(" ", Enumerable.Range(1, 400).Select(i => $"w{i}"));
        var model = new DocumentBuilder().Page(p => p.Table(t =>
        {
            t.Column(60).Column(60);
            t.HeaderRow("Key", "Value");
            t.Row("short", longText);
            t.Row("after", "the next row");
        })).Build();

        var bytes = ManagedPdfRenderer.Render(model, Fixed);

        using var document = PdfDocument.Open(bytes);
        Assert.True(document.NumberOfPages >= 2, $"{document.NumberOfPages} pages");
        var text = string.Concat(Enumerable.Range(1, document.NumberOfPages).Select(p => document.GetPage(p).Text));
        for (var i = 1; i <= 400; i++)
            Assert.Contains($"w{i}", text, StringComparison.Ordinal);
        Assert.Contains("the next row", text, StringComparison.Ordinal);

        // Nothing is drawn below the bottom margin, on any page; the header repeats where the row continues.
        var bottom = 25 * 72 / 25.4 - 0.5;
        for (var p = 1; p <= document.NumberOfPages; p++)
        {
            var page = document.GetPage(p);
            Assert.All(page.GetWords(), w => Assert.True(w.BoundingBox.Bottom >= bottom, $"'{w.Text}' at {w.BoundingBox.Bottom} on page {p}"));
            Assert.Contains(page.GetWords(), w => w.Text == "Value");
        }
    }

    [Fact]
    public void A_heading_never_ends_a_page_alone()
    {
        // Fillers push the heading towards the foot of page 1; whatever their count, the heading is on the
        // page of the paragraph it introduces (Typst's sticky blocks), and at some count it has to move.
        var pagesOfHeading = new HashSet<int>();
        for (var fillers = 26; fillers <= 36; fillers++)
        {
            var model = new DocumentBuilder().Page(p =>
            {
                for (var i = 1; i <= fillers; i++)
                    p.Paragraph(new TextNode { Content = $"Filler {i}" });
                p.Heading("Sticky heading", 2);
                p.Paragraph(new TextNode { Content = "After the heading" });
            }).Build();

            using var document = PdfDocument.Open(ManagedPdfRenderer.Render(model, Fixed));
            int? headingPage = null, afterPage = null;
            for (var p = 1; p <= document.NumberOfPages; p++)
            {
                var words = document.GetPage(p).GetWords().Select(w => w.Text).ToList();
                if (words.Contains("Sticky"))
                    headingPage = p;
                if (words.Contains("After"))
                    afterPage = p;
            }

            Assert.True(headingPage == afterPage, $"with {fillers} fillers the heading is on page {headingPage}, its paragraph on page {afterPage}");
            pagesOfHeading.Add(headingPage!.Value);
        }

        Assert.Equal([1, 2], pagesOfHeading.Order());
    }

    /// <summary>A node the engine does not know: every node of the model is rendered today, so one is made up.</summary>
    private sealed record UnknownNode : DocumentNode;

    [Fact]
    public void A_node_the_engine_does_not_know_fails_loudly_instead_of_vanishing()
    {
        var model = new DocumentBuilder().Page(p => p.Add(new UnknownNode())).Build();
        var error = Assert.Throws<PdfRenderException>(() => ManagedPdfRenderer.Render(model, Fixed));
        Assert.Contains("UnknownNode", error.Message, StringComparison.Ordinal);

        var inline = new DocumentBuilder().Page(p => p.Add(new ParagraphNode { Children = [new UnknownNode()] })).Build();
        error = Assert.Throws<PdfRenderException>(() => ManagedPdfRenderer.Render(inline, Fixed));
        Assert.Contains("UnknownNode", error.Message, StringComparison.Ordinal);
    }

    /// <summary>The benchmark report: a heading and a ten-column table with the benchmark's widths and alignments.</summary>
    internal static DocumentModel Report(int rows)
    {
        var builder = new DocumentBuilder().Title("Shipped lines, Q3").Page(p =>
        {
            p.Footer(new TextNode { Content = "Page " }, new FieldNode { FieldType = FieldType.Page }, new TextNode { Content = " of " }, new FieldNode { FieldType = FieldType.NumPages });
            p.Heading("Shipped lines, Q3", 2);
            p.Table(t =>
            {
                double[] widths = [10, 18, 30, 18, 10, 16, 14, 10, 16, 22];
                bool[] right = [false, false, false, false, true, true, true, true, true, false];
                for (var c = 0; c < widths.Length; c++)
                    t.Column(widths[c], right[c] ? TextAlign.Right : null);
                t.HeaderRow("#", "SKU", "Description", "Category", "Qty", "Unit price", "Discount", "VAT", "Net", "Shipped");
                string[] categories = ["Hardware", "Software", "Services", "Training"];
                var invariant = CultureInfo.InvariantCulture;
                for (var i = 1; i <= rows; i++)
                {
                    var quantity = 1 + i % 12;
                    var unitPrice = 9.5m + i % 37;
                    var discount = i % 5 == 0 ? 0.1m : 0m;
                    t.Row(i.ToString(invariant), $"SKU-{i:D5}", $"Line item {i} of the quarterly shipment", categories[i % 4],
                        quantity.ToString(invariant), unitPrice.ToString(invariant), discount.ToString(invariant), 0.22m.ToString(invariant),
                        (quantity * unitPrice * (1 - discount)).ToString(invariant), new DateTime(2026, 7, 1).AddDays(i % 92).ToString(invariant));
                }
            });
        });
        return builder.Build();
    }
}
