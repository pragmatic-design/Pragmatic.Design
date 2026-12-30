using System.Text;
using Pragmatic.Documents.Model;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Documents.Pdf.Tests.Tagging;

/// <summary>
///     A rendered file is tagged (ISO 32000-1 §14.7, §14.8): everything painted on a page is either content a structure
///     element owns, through an MCID the parent tree resolves to that element, or an artifact; the running header and footer
///     are pagination artifacts; headings and paragraphs are their standard structure types under one Document element.
/// </summary>
public class EveryPaintedOperatorIsTaggedTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);

    private static readonly PdfRenderOptions Options = new() { Now = Noon, PreferPackagedFonts = true };

    private static PdfResources Png => new() { ["png"] = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "interlaced.png")) };

    private static NodeStyle Framed => new() { BackgroundColor = "#EEEEEE", BorderWidth = 1, BorderColor = "#333333", PaddingTop = 4, PaddingBottom = 4, PaddingLeft = 4, PaddingRight = 4 };

    /// <summary>Every kind of block the engine draws, across two pages, with a header and footer and fields painted at the end.</summary>
    private static DocumentModel Rich() => new DocumentBuilder().Title("Tagged").Language("en-GB").Page(p =>
    {
        p.Header(new TextNode { Content = "Running header" });
        p.Footer(new ParagraphNode { Children = [new TextNode { Content = "Page " }, new FieldNode { FieldType = FieldType.Page }] });
        p.Toc(2, "Contents");
        p.Heading("Introduction", 1);
        p.Paragraph(new TextNode { Content = "Plain, " }, new TextNode { Content = "bold", Style = new NodeStyle { FontWeight = FontWeight.Bold } },
            new TextNode { Content = ", a " }, new HyperlinkNode { Href = "https://example.test", Children = [new TextNode { Content = "link" }] },
            new TextNode { Content = " and a note" }, new FootnoteNode { Content = "The note's text." });
        p.Add(new ParagraphNode { Children = [new TextNode { Content = "A framed paragraph, highlighted", Style = new NodeStyle { HighlightColor = "#FFFF00", Underline = true } }], Style = Framed });
        p.Add(new ListNode
        {
            Ordered = true,
            Items =
            [
                new ListItem { Content = [new TextNode { Content = "First" }] },
                new ListItem { Content = [new TextNode { Content = "Second" }], SubList = new ListNode { Items = [new ListItem { Content = [new TextNode { Content = "Nested" }] }] } },
            ],
        });
        p.Table(t => t.Column(40).Column(40).HeaderRow("A", "B").Row("1", "2"));
        p.Image("resource:png", width: 30, alt: "A test pattern");
        p.Barcode("https://example.test/42", BarcodeType.QrCode);
        p.HorizontalRule();
        p.PageBreak();
        p.Heading("Second page", 2);
        p.Paragraph(new TextNode { Content = "Page " }, new FieldNode { FieldType = FieldType.Page }, new TextNode { Content = " of " }, new FieldNode { FieldType = FieldType.NumPages });
    }).Build();

    [Fact]
    public void Every_operator_that_paints_is_owned_content_or_an_artifact()
    {
        var reader = PdfDocumentReader.Open(PdfRenderer.Render(Rich(), Png, Options));

        Assert.Equal(2, reader.Pages.Count);
        for (var index = 0; index < reader.Pages.Count; index++)
        {
            var (painted, _) = MarkedOperators.Walk(reader, reader.Pages[index]);
            Assert.NotEmpty(painted);
            foreach (var operation in painted)
                Assert.True(operation.Mcid is not null ^ operation.InArtifact, $"page {index + 1}: '{operation.Operator}' is {(operation.InArtifact ? "both content and an artifact" : "neither content nor an artifact")}");
        }
    }

    [Fact]
    public void Every_mcid_resolves_through_the_parent_tree_to_an_element_of_its_tag_on_its_page()
    {
        var reader = PdfDocumentReader.Open(PdfRenderer.Render(Rich(), Png, Options));
        var root = Assert.IsType<PdfDictionary>(reader.Resolve(reader.Catalog["StructTreeRoot"]));
        Assert.Equal(true, (reader.Get<PdfDictionary>(reader.Catalog, "MarkInfo")?["Marked"] as PdfBoolean)?.Value);
        var nums = reader.Get<PdfArray>(reader.Get<PdfDictionary>(root, "ParentTree"), "Nums");
        Assert.NotNull(nums);

        for (var index = 0; index < reader.Pages.Count; index++)
        {
            var page = reader.Pages[index];
            var (_, sequences) = MarkedOperators.Walk(reader, page);
            var key = reader.Get<PdfNumber>(page.Dictionary, "StructParents");
            Assert.NotNull(key);
            var parents = ParentsOf(reader, nums, (int)key.Value);
            Assert.Equal(sequences.Count, parents.Count);
            Assert.Equal(Enumerable.Range(0, sequences.Count), sequences.Select(s => s.Mcid).Order());
            foreach (var (tag, mcid) in sequences)
            {
                var element = Assert.IsType<PdfDictionary>(reader.Resolve(parents[mcid]));
                Assert.Equal(tag, reader.Get<PdfName>(element, "S")?.Value);
                Assert.True(Owns(reader, element, page, mcid), $"page {index + 1}: the {tag} element at MCID {mcid} does not list it as its content");
            }
        }
    }

    [Fact]
    public void Headings_and_paragraphs_are_their_standard_types_under_one_document_element()
    {
        var reader = PdfDocumentReader.Open(PdfRenderer.Render(Rich(), Png, Options));
        var root = Assert.IsType<PdfDictionary>(reader.Resolve(reader.Catalog["StructTreeRoot"]));
        var document = Assert.IsType<PdfDictionary>(reader.Resolve(root["K"] is PdfArray { Count: 1 } kids ? kids[0] : root["K"]));
        Assert.Equal("Document", reader.Get<PdfName>(document, "S")?.Value);

        var types = new List<string>();
        Collect(reader, document, types);
        Assert.Contains("H1", types);
        Assert.Contains("H2", types);
        Assert.Contains("P", types);
        Assert.Contains("Figure", types);
        Assert.True(reader.Get<PdfDictionary>(reader.Catalog, "ViewerPreferences")?["DisplayDocTitle"] is PdfBoolean { Value: true }, "the title is displayed in place of the file name");
    }

    [Fact]
    public void Every_list_item_owns_its_label_and_its_body_apart()
    {
        // The label and the body are painted one after the other with nothing between: each must still be its own element
        // with its own content, not the body's text carried on in the label's sequence.
        var reader = PdfDocumentReader.Open(PdfRenderer.Render(Rich(), Png, Options));
        var root = Assert.IsType<PdfDictionary>(reader.Resolve(reader.Catalog["StructTreeRoot"]));
        var items = new List<PdfDictionary>();
        Gather(Assert.IsType<PdfDictionary>(reader.Resolve(root["K"])));

        Assert.NotEmpty(items);
        foreach (var item in items)
        {
            var parts = Children(reader, item).Select(child => reader.Get<PdfName>(child, "S")?.Value).ToList();
            Assert.Equal(["Lbl", "LBody"], parts);
        }

        void Gather(PdfDictionary element)
        {
            if (reader.Get<PdfName>(element, "S")?.Value == "LI")
                items.Add(element);
            foreach (var child in Children(reader, element))
                Gather(child);
        }
    }

    [Fact]
    public void The_running_header_and_footer_are_pagination_artifacts()
    {
        var reader = PdfDocumentReader.Open(PdfRenderer.Render(Rich(), Png, Options));
        var content = Encoding.ASCII.GetString(PdfPageContent.Read(reader, reader.Pages[0]).Span);

        Assert.Contains("/Artifact <</Type /Pagination /Subtype /Header>> BDC", content);
        Assert.Contains("/Artifact <</Type /Pagination /Subtype /Footer>> BDC", content);
    }

    // The parent tree written flat, as this engine writes it: Nums alone, no Kids.
    private static PdfArray ParentsOf(PdfDocumentReader reader, PdfArray nums, int key)
    {
        for (var i = 0; i + 1 < nums.Count; i += 2)
        {
            if (nums[i] is PdfNumber number && (int)number.Value == key)
                return Assert.IsType<PdfArray>(reader.Resolve(nums[i + 1]));
        }

        throw new Xunit.Sdk.XunitException($"no parent tree entry for StructParents {key}");
    }

    // An element owns an MCID on a page when its /K lists it: as an integer with the element's own /Pg, or as a marked-content reference.
    private static bool Owns(PdfDocumentReader reader, PdfDictionary element, PdfPage page, int mcid)
    {
        var kids = reader.Resolve(element["K"]) switch
        {
            PdfArray array => Enumerable.Range(0, array.Count).Select(i => reader.Resolve(array[i])).ToList(),
            { } single => [single],
            null => [],
        };

        foreach (var kid in kids)
        {
            if (kid is PdfNumber number && (int)number.Value == mcid && SamePage(element["Pg"]))
                return true;
            if (kid is PdfDictionary { } reference && reader.Get<PdfName>(reference, "Type")?.Value == "MCR"
                && reader.Get<PdfNumber>(reference, "MCID") is { } id && (int)id.Value == mcid && SamePage(reference["Pg"] ?? element["Pg"]))
                return true;
        }

        return false;

        bool SamePage(PdfObject? pg) => pg is PdfIndirect indirect && ReferenceEquals(reader.Resolve(indirect), page.Dictionary);
    }

    private static void Collect(PdfDocumentReader reader, PdfDictionary element, List<string> types)
    {
        if (reader.Get<PdfName>(element, "S")?.Value is { } type)
            types.Add(type);
        foreach (var child in Children(reader, element))
            Collect(reader, child, types);
    }

    // The elements an element's /K lists: an array of kids, or a single kid on its own.
    private static IEnumerable<PdfDictionary> Children(PdfDocumentReader reader, PdfDictionary element)
    {
        var kids = reader.Resolve(element["K"]) switch
        {
            PdfArray array => Enumerable.Range(0, array.Count).Select(i => reader.Resolve(array[i])).ToList(),
            { } single => [single],
            null => [],
        };
        return kids.OfType<PdfDictionary>().Where(kid => kid["S"] is not null);
    }
}
