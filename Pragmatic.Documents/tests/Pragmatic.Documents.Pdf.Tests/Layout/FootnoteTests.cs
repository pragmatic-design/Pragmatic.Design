using Pragmatic.Documents.Model;
using Pragmatic.Documents.Pdf.Layout;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Pragmatic.Documents.Pdf.Tests.Layout;

/// <summary>
///     Footnotes through an independent reader: numbered through the document, each note at the foot of
///     the page its mark is on, above the bottom margin and below the body, in order; a mark whose note
///     does not fit under it moves to the next page with the note.
/// </summary>
public class FootnoteTests
{
    private static readonly ManagedPdfRenderOptions Fixed = new() { Now = new DateTimeOffset(2026, 10, 18, 12, 0, 0, TimeSpan.Zero) };

    private const double BottomMargin = 25 * 72 / 25.4;

    [Fact]
    public void Notes_sit_at_the_foot_of_the_page_their_mark_is_on_in_order()
    {
        var model = new DocumentBuilder().Page(p =>
        {
            p.Paragraph(
                new TextNode { Content = "Body text" },
                new FootnoteNode { Content = "footnote-one explains the body" },
                new TextNode { Content = " continues" },
                new FootnoteNode { Content = "footnote-two adds a remark" });
            p.Footnote("footnote-three stands alone as a block");
            p.PageBreak();
            p.Paragraph(new TextNode { Content = "Second page" }, new FootnoteNode { Content = "footnote-four is here" });
        }).Build();

        var bytes = ManagedPdfRenderer.Render(model, Fixed);

        using var document = PdfDocument.Open(bytes);
        Assert.Equal(2, document.NumberOfPages);
        var first = document.GetPage(1).GetWords().ToList();
        var second = document.GetPage(2).GetWords().ToList();

        var body = Word(first, "Body");
        var one = Word(first, "footnote-one");
        var two = Word(first, "footnote-two");
        var three = Word(first, "footnote-three");
        Assert.DoesNotContain(first, w => w.Text == "footnote-four");
        Assert.Contains(second, w => w.Text == "footnote-four");

        // Below the body, in order, and above the bottom margin.
        Assert.True(one.BoundingBox.Top < body.BoundingBox.Bottom, "the first note is under the body");
        Assert.True(two.BoundingBox.Top < one.BoundingBox.Bottom, "notes follow in order");
        Assert.True(three.BoundingBox.Top < two.BoundingBox.Bottom, "notes follow in order");
        Assert.True(three.BoundingBox.Bottom >= BottomMargin - 0.5, $"the last note ends at {three.BoundingBox.Bottom}, inside the bottom margin");

        // Numbered through the document: the marks are superscripts at 0.6 of the text size.
        Assert.Equal(["1", "2", "3"], Marks(first, 11 * 0.6));
        Assert.Equal(["4"], Marks(second, 11 * 0.6));
        // The entries carry their number too, at 0.6 of the entry's size.
        Assert.Equal(["1", "2", "3"], Marks(first, 11 * 0.85 * 0.6));
    }

    [Theory]
    [InlineData(28)]
    [InlineData(30)]
    [InlineData(31)]
    [InlineData(32)]
    [InlineData(33)]
    [InlineData(34)]
    public void A_mark_near_the_foot_moves_to_the_next_page_with_its_note(int fillers)
    {
        var model = new DocumentBuilder().Page(p =>
        {
            for (var i = 1; i <= fillers; i++)
                p.Paragraph(new TextNode { Content = $"Filler {i}" });
            p.Paragraph(new TextNode { Content = "Marked" }, new FootnoteNode { Content = "footnote-moved " + string.Join(" ", Enumerable.Repeat("goes with its mark", 8)) });
        }).Build();

        var bytes = ManagedPdfRenderer.Render(model, Fixed);

        using var document = PdfDocument.Open(bytes);
        var markPage = PageOf(document, "Marked");
        var notePage = PageOf(document, "footnote-moved");
        Assert.Equal(markPage, notePage);
        foreach (var word in document.GetPage(notePage).GetWords())
            Assert.True(word.BoundingBox.Bottom >= BottomMargin - 0.5, $"'{word.Text}' at {word.BoundingBox.Bottom} is inside the bottom margin");
    }

    [Fact]
    public void A_note_in_a_table_cell_is_laid_out_too()
    {
        var model = new DocumentBuilder().Page(p => p.Table(t =>
        {
            t.Column(60).Column(60);
            t.Row(new TableRow
            {
                Cells =
                [
                    new TableCell { Content = [new TextNode { Content = "Cell" }, new FootnoteNode { Content = "footnote-cell from a table" }] },
                    new TableCell { Content = [new TextNode { Content = "Other" }] },
                ],
            });
        })).Build();

        var bytes = ManagedPdfRenderer.Render(model, Fixed);

        using var document = PdfDocument.Open(bytes);
        var words = document.GetPage(1).GetWords().ToList();
        Assert.True(Word(words, "footnote-cell").BoundingBox.Top < Word(words, "Cell").BoundingBox.Bottom);
    }

    [Fact]
    public void A_note_in_a_footer_fails_loudly()
    {
        var model = new DocumentBuilder().Page(p =>
        {
            p.Footer(new TextNode { Content = "Footer" }, new FootnoteNode { Content = "not here" });
            p.Paragraph(new TextNode { Content = "Body" });
        }).Build();
        var error = Assert.Throws<PdfRenderException>(() => ManagedPdfRenderer.Render(model, Fixed));
        Assert.Contains("footer", error.Message, StringComparison.Ordinal);
    }

    private static Word Word(List<Word> words, string text) => Assert.Single(words, w => w.Text == text);

    private static string[] Marks(List<Word> words, double size)
        => words.Where(w => w.Letters.All(l => Math.Abs(l.PointSize - size) < 0.05) && w.Text.All(char.IsAsciiDigit)).Select(w => w.Text).ToArray();

    private static int PageOf(PdfDocument document, string word)
    {
        for (var p = 1; p <= document.NumberOfPages; p++)
        {
            if (document.GetPage(p).GetWords().Any(w => w.Text == word))
                return p;
        }

        throw new Xunit.Sdk.XunitException($"'{word}' is on no page");
    }
}
