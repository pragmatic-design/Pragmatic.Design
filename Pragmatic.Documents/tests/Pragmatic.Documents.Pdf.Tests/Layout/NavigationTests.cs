using Pragmatic.Documents.Model;
using Pragmatic.Documents.Pdf.Layout;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Actions;
using UglyToad.PdfPig.Annotations;
using UglyToad.PdfPig.Outline;

namespace Pragmatic.Documents.Pdf.Tests.Layout;

/// <summary>Links, bookmarks and the outline, read back by PdfPig: a link goes where it says, a heading is in the outline on its page.</summary>
public class NavigationTests
{
    private static readonly ManagedPdfRenderOptions Fixed = new() { Now = new DateTimeOffset(2026, 10, 18, 12, 0, 0, TimeSpan.Zero) };

    [Fact]
    public void Headings_make_the_outline_nested_by_level_with_their_pages()
    {
        var model = new DocumentBuilder().Title("Outlined").Page(p =>
        {
            p.Heading("Chapter 1", 1);
            p.Paragraph(new TextNode { Content = "Text." });
            p.Heading("Section 1.1", 2);
            p.Paragraph(new TextNode { Content = "More." });
            p.PageBreak();
            p.Heading("Chapter 2", 1);
        }).Build();

        using var document = PdfDocument.Open(ManagedPdfRenderer.Render(model, Fixed));
        Assert.True(document.TryGetBookmarks(out var bookmarks));
        var roots = bookmarks.Roots.ToList();
        Assert.Equal(["Chapter 1", "Chapter 2"], roots.Select(r => r.Title));
        var chapter1 = Assert.IsType<DocumentBookmarkNode>(roots[0]);
        Assert.Equal(1, chapter1.PageNumber);
        var section = Assert.Single(chapter1.Children);
        Assert.Equal("Section 1.1", section.Title);
        Assert.Equal(2, Assert.IsType<DocumentBookmarkNode>(roots[1]).PageNumber);
    }

    [Fact]
    public void A_hyperlink_is_a_link_annotation_over_its_words()
    {
        var model = new DocumentBuilder().Page(p => p.Add(new ParagraphNode
        {
            Children =
            [
                new TextNode { Content = "See " },
                new HyperlinkNode { Href = "https://example.test/docs", Children = [new TextNode { Content = "the docs" }] },
                new TextNode { Content = " now." },
            ],
        })).Build();

        using var document = PdfDocument.Open(ManagedPdfRenderer.Render(model, Fixed));
        var page = document.GetPage(1);
        var link = Assert.Single(page.GetAnnotations());
        Assert.Equal(AnnotationType.Link, link.Type);
        var action = Assert.IsType<UriAction>(link.Action);
        Assert.Equal("https://example.test/docs", action.Uri);

        // The annotation covers "the docs" and not "See".
        var words = page.GetWords().ToList();
        var the = words.First(w => w.Text == "the");
        var docs = words.First(w => w.Text == "docs");
        var see = words.First(w => w.Text == "See");
        Assert.True(link.Rectangle.Left <= the.BoundingBox.Left + 0.5 && link.Rectangle.Right >= docs.BoundingBox.Right - 0.5, "the link does not cover its words");
        Assert.True(link.Rectangle.Left > see.BoundingBox.Right - 0.5, "the link covers 'See'");
    }

    [Fact]
    public void An_internal_link_goes_to_its_bookmark_on_a_later_page()
    {
        var model = new DocumentBuilder().Page(p =>
        {
            p.Hyperlink("#appendix", "Jump to the appendix");
            p.PageBreak();
            p.Bookmark("appendix", new HeadingNode { Content = "Appendix", Level = 1 });
        }).Build();

        using var document = PdfDocument.Open(ManagedPdfRenderer.Render(model, Fixed));
        var link = Assert.Single(document.GetPage(1).GetAnnotations());
        var action = Assert.IsType<GoToAction>(link.Action);
        Assert.Equal(2, action.Destination.PageNumber);
    }
}
