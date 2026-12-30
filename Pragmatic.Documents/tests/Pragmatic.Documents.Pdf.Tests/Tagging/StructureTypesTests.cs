using System.Text;
using Pragmatic.Documents.Model;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Documents.Pdf.Tests.Tagging;

/// <summary>
///     The structure types beyond headings and paragraphs (ISO 32000-1 §14.8.4, ISO 14289-1 §7): a table as rows of header
///     and data cells with their scope and spans, its header repeated on a later page as an artifact; a table of contents as
///     items; a link as a Link element holding the annotation over its text; a note with an /ID, never inside a table.
/// </summary>
public class StructureTypesTests
{
    private static readonly PdfRenderOptions Options = new() { Now = new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero), PreferPackagedFonts = true };

    private static TableCell Cell(string text, int colSpan = 1, int rowSpan = 1) => new() { Content = [new TextNode { Content = text }], ColSpan = colSpan, RowSpan = rowSpan };

    /// <summary>A note on the first page, then a table that breaks onto the second with its header repeated, a row span and a column span in it.</summary>
    private static DocumentModel LongTable() => new DocumentBuilder().Title("Table").Language("en-GB").Page(p =>
    {
        p.Paragraph(new TextNode { Content = "A paragraph with a note" }, new FootnoteNode { Content = "The note, drawn as the page closes inside the table." });
        p.Table(t =>
        {
            t.Column(30).Column(30).Column(30).HeaderRow("Item", "Kind", "Amount");
            t.Row(new TableRow { Cells = [Cell("Spans two rows", rowSpan: 2), Cell("Spans two columns", colSpan: 2)] });
            t.Row(new TableRow { Cells = [Cell("Beside the span"), Cell("1.00")] });
            for (var i = 0; i < 80; i++)
                t.Row("Item " + i, "Kind", "2.00");
        });
    }).Build();

    [Fact]
    public void A_table_is_rows_of_header_cells_heading_their_columns_and_data_cells_with_their_spans()
    {
        var tree = StructureTreeView.Open(PdfRenderer.Render(LongTable(), options: Options));
        Assert.True(tree.Reader.Pages.Count >= 2, "the table breaks onto a second page");

        var table = Assert.Single(tree.OfType("Table"));
        var rows = tree.Children(table);
        Assert.Equal(83, rows.Count); // the header, the two spanning rows, eighty more
        Assert.All(rows, row => Assert.Equal("TR", tree.Type(row)));

        var header = tree.Children(rows[0]);
        Assert.Equal(["TH", "TH", "TH"], header.Select(tree.Type));
        Assert.All(header, th => Assert.Equal("Column", (tree.TableAttribute(th, "Scope") as PdfName)?.Value));

        var spanning = tree.Children(rows[1]);
        Assert.Equal(["TD", "TD"], spanning.Select(tree.Type));
        Assert.Equal(2, (tree.TableAttribute(spanning[0], "RowSpan") as PdfNumber)?.Value);
        Assert.Equal(2, (tree.TableAttribute(spanning[1], "ColSpan") as PdfNumber)?.Value);
        Assert.Equal(2, tree.Children(rows[2]).Count); // the row under the span leaves its column out
        Assert.All(rows.Skip(3), row => Assert.Equal(3, tree.Children(row).Count));
    }

    [Fact]
    public void The_header_repeated_on_a_later_page_is_an_artifact_not_a_second_header_row()
    {
        var pdf = PdfRenderer.Render(LongTable(), options: Options);
        var tree = StructureTreeView.Open(pdf);

        // One TH per header cell in the whole file, though the header is drawn on every page.
        Assert.Equal(3, tree.OfType("TH").Count);
        var second = Encoding.ASCII.GetString(PdfPageContent.Read(tree.Reader, tree.Reader.Pages[1]).Span);
        Assert.DoesNotContain("/TH <<", second, StringComparison.Ordinal);
        var (painted, _) = MarkedOperators.Walk(tree.Reader, tree.Reader.Pages[1]);
        Assert.Contains(painted, operation => operation.InArtifact && operation.Operator is "TJ" or "Tj");
    }

    [Fact]
    public void A_note_drawn_as_a_page_breaks_inside_a_table_goes_beside_the_table_with_an_id()
    {
        var tree = StructureTreeView.Open(PdfRenderer.Render(LongTable(), options: Options));

        var notes = tree.All().Where(e => tree.Type(e.Element) == "Note").ToList();
        var note = Assert.Single(notes);
        Assert.DoesNotContain(note.ParentType, new[] { "Table", "TR", "L", "LI", "TOC" });
        Assert.Equal("note-1", Encoding.ASCII.GetString(Assert.IsType<PdfString>(tree.Reader.Resolve(note.Element["ID"])).Bytes.Span));
    }

    [Fact]
    public void A_table_of_contents_is_an_item_per_entry_each_holding_the_link_to_its_heading()
    {
        var model = new DocumentBuilder().Title("Contents").Language("en-GB").Page(p =>
        {
            p.Toc(2, "Contents");
            p.Heading("One", 1);
            p.Heading("Two", 2);
        }).Build();
        var tree = StructureTreeView.Open(PdfRenderer.Render(model, options: Options));

        var toc = Assert.Single(tree.OfType("TOC"));
        var items = tree.Children(toc);
        Assert.Equal(["TOCI", "TOCI", "TOCI"], items.Select(tree.Type)); // the contents' own title, then One and Two
        Assert.All(items, item => Assert.Contains(tree.Children(item), child => tree.Type(child) == "Link"));
    }

    [Fact]
    public void A_link_is_an_element_holding_its_text_and_the_annotation_which_names_it_back()
    {
        var model = new DocumentBuilder().Title("Links").Language("en-GB").Page(p => p.Paragraph(
            new TextNode { Content = "Read " },
            new HyperlinkNode { Href = "https://example.test/source", Children = [new TextNode { Content = "the source" }] },
            new TextNode { Content = " first." })).Build();
        var tree = StructureTreeView.Open(PdfRenderer.Render(model, options: Options));
        var reader = tree.Reader;

        var link = Assert.Single(tree.OfType("Link"));
        var kids = tree.Kids(link);
        Assert.Contains(kids, kid => kid is PdfNumber); // the text, as marked content
        var reference = Assert.Single(kids.OfType<PdfDictionary>(), kid => reader.Get<PdfName>(kid, "Type")?.Value == "OBJR");

        var page = reader.Pages[0].Dictionary;
        Assert.Equal("S", reader.Get<PdfName>(page, "Tabs")?.Value);
        var annotations = reader.Get<PdfArray>(page, "Annots")!;
        Assert.Equal(1, annotations.Count);
        var annotation = Assert.IsType<PdfDictionary>(reader.Resolve(annotations[0]));
        Assert.Same(annotation, reader.Resolve(reference["Obj"]));
        Assert.Equal("the source", Encoding.BigEndianUnicode.GetString(TextBytes(reader.Get<PdfString>(annotation, "Contents")!)));

        // The annotation's /StructParent resolves, through the parent tree, to the Link element.
        var key = (int)reader.Get<PdfNumber>(annotation, "StructParent")!.Value;
        var nums = reader.Get<PdfArray>(reader.Get<PdfDictionary>(tree.Root, "ParentTree"), "Nums")!;
        var entry = Enumerable.Range(0, nums.Count / 2).Single(n => (int)((PdfNumber)nums[2 * n]!).Value == key);
        Assert.Same(link, reader.Resolve(nums[2 * entry + 1]));
    }

    // A text string written as UTF-16BE with its byte order mark, or as plain ASCII.
    private static byte[] TextBytes(PdfString text)
    {
        var bytes = text.Bytes.ToArray();
        return bytes is [0xFE, 0xFF, ..] ? bytes[2..] : Encoding.BigEndianUnicode.GetBytes(Encoding.ASCII.GetString(bytes));
    }
}
