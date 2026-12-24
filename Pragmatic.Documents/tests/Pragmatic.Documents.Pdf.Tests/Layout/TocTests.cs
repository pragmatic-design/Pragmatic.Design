using Pragmatic.Documents.Model;
using Pragmatic.Documents.Pdf.Layout;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Actions;

namespace Pragmatic.Documents.Pdf.Tests.Layout;

/// <summary>
///     A table of contents in the flow, with the right page numbers filled in at the end, and page
///     fields in the body resolved the same way.
/// </summary>
public class TocTests
{
    private static readonly ManagedPdfRenderOptions Fixed = new() { Now = new DateTimeOffset(2026, 10, 18, 12, 0, 0, TimeSpan.Zero) };

    [Fact]
    public void The_contents_list_the_headings_with_their_pages_and_link_to_them()
    {
        var filler = string.Join(" ", Enumerable.Repeat("Lorem ipsum dolor sit amet.", 10));
        var model = new DocumentBuilder().Page(p =>
        {
            p.Toc(maxLevel: 2, title: "Contents");
            p.Heading("Chapter 1", 1);
            p.Paragraph(new TextNode { Content = filler });
            p.Heading("Section 1.1", 2);
            p.Heading("Detail 1.1.1", 3); // beyond the depth: not listed
            p.PageBreak();
            p.Heading("Chapter 2", 1);
            p.Paragraph(new TextNode { Content = filler });
        }).Build();

        using var document = PdfDocument.Open(ManagedPdfRenderer.Render(model, Fixed));
        var first = document.GetPage(1);
        var words = first.GetWords().Select(w => w.Text).ToList();
        Assert.Contains("Contents", words);

        // Entries read "Chapter 1 ....... 1", "Section 1.1 ....... 1", "Chapter 2 ....... 2"; "Detail" (level 3) has no entry.
        var lines = first.GetWords().GroupBy(w => Math.Round(w.BoundingBox.Bottom)).OrderByDescending(g => g.Key).Select(g => string.Join(" ", g.OrderBy(w => w.BoundingBox.Left).Select(w => w.Text))).ToList();
        Assert.DoesNotContain(lines, l => l.StartsWith("Detail", StringComparison.Ordinal) && l.Contains(". ", StringComparison.Ordinal));
        var chapter1 = lines.First(l => l.StartsWith("Chapter 1 ", StringComparison.Ordinal) && l.Contains('.'));
        var section = lines.First(l => l.StartsWith("Section 1.1 ", StringComparison.Ordinal) && l.Contains(". "));
        var chapter2 = lines.First(l => l.StartsWith("Chapter 2 ", StringComparison.Ordinal) && l.Contains('.'));
        Assert.EndsWith(" 1", chapter1, StringComparison.Ordinal);
        Assert.EndsWith(" 1", section, StringComparison.Ordinal);
        Assert.EndsWith(" 2", chapter2, StringComparison.Ordinal);

        // Every entry links to its heading's page.
        var links = first.GetAnnotations().Select(a => Assert.IsType<GoToAction>(a.Action).Destination.PageNumber).ToList();
        Assert.Contains(2, links);
        Assert.Contains(1, links);
    }

    [Fact]
    public void Page_fields_in_the_body_show_the_final_numbers()
    {
        var model = new DocumentBuilder().Page(p =>
        {
            p.Paragraph(new TextNode { Content = "This is page " }, new FieldNode { FieldType = FieldType.Page }, new TextNode { Content = " of " }, new FieldNode { FieldType = FieldType.NumPages });
            p.PageBreak();
            p.Paragraph(new TextNode { Content = "And this is page " }, new FieldNode { FieldType = FieldType.Page }, new TextNode { Content = " of " }, new FieldNode { FieldType = FieldType.NumPages });
            p.PageBreak();
            p.Text("Last.");
        }).Build();

        using var document = PdfDocument.Open(ManagedPdfRenderer.Render(model, Fixed));
        Assert.Equal(3, document.NumberOfPages);
        var one = string.Join(" ", document.GetPage(1).GetWords().Select(w => w.Text));
        var two = string.Join(" ", document.GetPage(2).GetWords().Select(w => w.Text));
        Assert.Equal("This is page 1 of 3", one);
        Assert.Equal("And this is page 2 of 3", two);
    }
}
