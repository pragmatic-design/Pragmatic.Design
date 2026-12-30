using Pragmatic.Documents.Model;
using Pragmatic.Pdf;

namespace Pragmatic.Documents.Pdf.Tests.Tagging;

/// <summary>
///     A rendered file's structure tree read back through the public <see cref="PdfDocument.ReadStructure" />: the elements
///     the renderer wrote, in document order, each with the text of its own marked content and its descendants', a link with
///     the annotation it holds, and the running header and footer in no element's text, since they are artifacts.
/// </summary>
public class StructureReadingTests
{
    private static readonly PdfRenderOptions Options = new() { Now = new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero), PreferPackagedFonts = true };

    private static PdfStructureTree Read()
    {
        var model = new DocumentBuilder().Title("Reading").Language("en-GB").Page(p =>
        {
            p.Header(new TextNode { Content = "Running header" });
            p.Footer(new TextNode { Content = "Running footer" });
            p.Heading("Introduction", 1);
            p.Paragraph(
                new TextNode { Content = "Read with " },
                new HyperlinkNode { Href = "https://example.test/source", Children = [new TextNode { Content = "the source" }] },
                new TextNode { Content = " beside it." });
            p.Add(new ListNode { Items = [new ListItem { Content = [new TextNode { Content = "First point" }] }, new ListItem { Content = [new TextNode { Content = "Second point" }] }] });
            p.Table(t =>
            {
                t.Column(40).Column(40).HeaderRow("Item", "Amount");
                t.Row("Pencil", "1.50");
            });
        }).Build();
        var opened = PdfDocument.Open(PdfRenderer.Render(model, options: Options));
        Assert.True(opened.TryGetValue(out var document), opened.IsFailure ? opened.Error.Reason : null);
        var read = document.ReadStructure();
        Assert.True(read.TryGetValue(out var tree), read.IsFailure ? read.Error.Reason : null);
        return tree;
    }

    private static IEnumerable<PdfStructureElement> All(IEnumerable<PdfStructureElement> elements)
        => elements.SelectMany(e => All(e.Children).Prepend(e));

    [Fact]
    public void The_tree_comes_back_as_the_renderer_wrote_it_with_the_document_language()
    {
        var tree = Read();

        Assert.True(tree.IsTagged);
        Assert.Equal("en-GB", tree.Language);
        var document = Assert.Single(tree.Elements);
        Assert.Equal("Document", document.Type);
        Assert.Equal("Document", document.StandardType);
        Assert.Equal(["H1", "P", "L", "Table"], document.Children.Select(e => e.Type));
        Assert.All(All(tree.Elements).Where(e => e.Content.Count > 0), e => Assert.Equal(1, e.Page));
    }

    [Fact]
    public void Each_element_carries_the_text_of_its_content_and_its_descendants()
    {
        var document = Assert.Single(Read().Elements);
        var children = document.Children;

        Assert.Equal("Introduction", children[0].Text);
        Assert.Equal("Read with the source beside it.", children[1].Text);
        var items = children[2].Children.Where(e => e.Type == "LI").ToList();
        Assert.Equal(2, items.Count);
        Assert.EndsWith("First point", items[0].Text, StringComparison.Ordinal);
        var rows = children[3].Children;
        Assert.Equal(["Item", "Amount"], rows[0].Children.Select(c => c.Text));
        Assert.Equal(["TH", "TH"], rows[0].Children.Select(c => c.Type));
        Assert.Equal(["Pencil", "1.50"], rows[1].Children.Select(c => c.Text));
    }

    [Fact]
    public void A_link_element_holds_its_annotation_and_the_artifacts_are_in_no_element()
    {
        var tree = Read();
        var all = All(tree.Elements).ToList();

        var link = Assert.Single(all, e => e.Type == "Link");
        Assert.Equal("the source", link.Text);
        var annotation = Assert.Single(link.Annotations);
        Assert.Equal("Link", annotation.Subtype);
        Assert.Equal(new Uri("https://example.test/source"), annotation.Uri);
        Assert.Equal(1, annotation.Page);

        Assert.DoesNotContain(all, e => e.Text.Contains("Running", StringComparison.Ordinal));
    }
}
