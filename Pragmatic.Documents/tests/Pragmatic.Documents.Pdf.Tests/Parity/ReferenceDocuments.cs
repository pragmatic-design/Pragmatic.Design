using System.Globalization;
using Pragmatic.Documents.Model;

namespace Pragmatic.Documents.Pdf.Tests.Parity;

/// <summary>
///     The documents the native engine rendered before it was replaced, one per group of nodes, so every
///     <see cref="DocumentModel" /> node, the block and table styles, images and fonts are covered. Each is
///     compared page by page with what the managed renderer draws (<see cref="TheManagedPagesLookLikeTheNativeOnesTests" />).
/// </summary>
/// <remarks>
///     Every family is Noto Sans, the first of the native engine's defaults and the font the managed renderer
///     carries, so the two are compared on the same glyphs. No <c>Date</c>, <c>Time</c> or <c>FileName</c>
///     field: the native engine read the clock, and named the file its own way.
/// </remarks>
internal static class ReferenceDocuments
{
    public static readonly IReadOnlyList<ReferenceDocument> All =
    [
        new("text", Text()),
        new("spacing", Spacing()),
        new("headings", Headings()),
        new("lists", Lists()),
        new("table", Table()),
        new("table-styles", TableStyles()),
        new("blocks", Blocks()),
        new("navigation", Navigation()),
        new("fields", Fields()),
        new("images", Images(), Images: true),
        // No barcodes: the native engine drew a BarcodeNode from a PNG resource the caller generated beforehand, so
        // its output is that PNG's; the managed engine draws the code as vectors, checked by decoding it (ABarcodeIsDrawnWithoutAResourceTests).
        new("long-table", LongTable()),
        // No page sizes: the native engine gave every page the document's size and orientation, so a page's own
        // size has no native reference; PageTests checks it.
    ];

    private const string Prose = "The quick brown fox jumps over the lazy dog, and a second sentence follows it to fill the line out so the paragraph wraps more than once within the margins of the page.";

    // Body text is a ParagraphNode, not a TextNode: the native engine ran consecutive TextNodes on the page into one
    // paragraph, where DOCX and the managed engine make each a paragraph of its own.
    private static DocumentModel Text() => new DocumentBuilder().Title("Text").Page(p =>
    {
        p.Paragraph(new TextNode { Content = Prose });
        p.Paragraph(
            new TextNode { Content = "Runs: " },
            new TextNode { Content = "bold", Style = new NodeStyle { FontWeight = FontWeight.Bold } },
            new TextNode { Content = ", " },
            new TextNode { Content = "red", Style = new NodeStyle { Color = "#C00000" } },
            new TextNode { Content = ", " },
            new TextNode { Content = "underlined", Style = new NodeStyle { Underline = true } },
            new TextNode { Content = ", " },
            new TextNode { Content = "struck", Style = new NodeStyle { Strikethrough = true } },
            new TextNode { Content = ", " },
            new TextNode { Content = "highlighted", Style = new NodeStyle { HighlightColor = "#FFF2A8" } },
            new TextNode { Content = ", E=mc" },
            new TextNode { Content = "2", Style = new NodeStyle { VerticalPosition = VerticalPosition.Superscript } },
            new TextNode { Content = " and H" },
            new TextNode { Content = "2", Style = new NodeStyle { VerticalPosition = VerticalPosition.Subscript } },
            new TextNode { Content = "O." });
        p.Text("Twenty points.", new NodeStyle { FontSize = 20 });
        p.Text("Centred.", new NodeStyle { TextAlign = TextAlign.Center });
        p.Text("Right.", new NodeStyle { TextAlign = TextAlign.Right });
        p.Text(Prose + " " + Prose, new NodeStyle { TextAlign = TextAlign.Justify });
        p.Paragraph(new TextNode { Content = "Àccénted Ünïcode — “quotes”, €, ½, Ωμέγα, Кириллица." });
    }).Build();

    /// <summary>The styles the native engine ignored: its pages are the same text without them, a difference the bound states.</summary>
    private static DocumentModel Spacing() => new DocumentBuilder().Title("Spacing").Page(p =>
    {
        p.Text("Twenty points, spaced.", new NodeStyle { FontSize = 20, LetterSpacing = 1 });
        p.Text(Prose, new NodeStyle { LineHeight = 1.8, FirstLineIndent = 12 });
    }).Build();

    private static DocumentModel Headings() => new DocumentBuilder().Title("Headings").Page(p =>
    {
        for (var level = 1; level <= 6; level++)
        {
            p.Heading($"Heading level {level}", level);
            p.Text("A paragraph under it.");
        }
    }).Build();

    private static DocumentModel Lists() => new DocumentBuilder().Title("Lists").Page(p =>
    {
        p.Add(new ListNode
        {
            Items =
            [
                new ListItem { Content = [new TextNode { Content = "First bullet" }] },
                new ListItem
                {
                    Content = [new TextNode { Content = "Second bullet, with a list inside" }],
                    SubList = new ListNode
                    {
                        Ordered = true,
                        Items = [new ListItem { Content = [new TextNode { Content = "Nested one" }] }, new ListItem { Content = [new TextNode { Content = "Nested two" }] }],
                    },
                },
                new ListItem { Content = [new TextNode { Content = Prose }] },
            ],
        });
        p.Add(new ListNode
        {
            Ordered = true,
            Items = [.. Enumerable.Range(1, 12).Select(i => new ListItem { Content = [new TextNode { Content = $"Numbered item {i}" }] })],
        });
    }).Build();

    private static DocumentModel Table() => new DocumentBuilder().Title("Table").Page(p => p.Table(t =>
    {
        t.Column(60).Column(null).Column(30, TextAlign.Right);
        t.HeaderRow("Item", "Description", "Amount");
        t.Row("A-1", "Widget, the standard one", "12.50");
        t.Row("A-2", Prose, "1,024.00");
        t.Row("A-3", "Gadget", "7.00");
    })).Build();

    private static DocumentModel TableStyles() => new DocumentBuilder().Title("Table styles").Page(p => p.Add(new TableNode
    {
        // Border widths in millimetres, as the managed engine reads them (and HorizontalRuleNode.Thickness is).
        Style = new NodeStyle { BorderColor = "#1F4E79", BorderWidth = 0.4, MarginTop = 6 },
        Columns = [new TableColumn { Width = 40 }, new TableColumn { Width = 50 }, new TableColumn()],
        Header = new TableRow
        {
            Style = new NodeStyle { BackgroundColor = "#1F4E79", Color = "#FFFFFF", FontWeight = FontWeight.Bold },
            Cells = [Cell("Key"), Cell("Value"), Cell("Note")],
        },
        Rows =
        [
            new TableRow { Cells = [Cell("Spans two", colSpan: 2), Cell("dashed", new NodeStyle { BorderStyle = BorderStyle.Dashed })] },
            new TableRow
            {
                Style = new NodeStyle { BackgroundColor = "#EAF1FB" },
                Cells = [Cell("Runs down", rowSpan: 2, style: new NodeStyle { CellVerticalAlign = CellVerticalAlign.Middle }), Cell("dotted", new NodeStyle { BorderStyle = BorderStyle.Dotted }), Cell(Prose)],
            },
            new TableRow { Cells = [Cell("double", new NodeStyle { BorderStyle = BorderStyle.Double, BorderWidth = 0.8 }), Cell("bottom", new NodeStyle { CellVerticalAlign = CellVerticalAlign.Bottom })] },
        ],
    })).Build();

    private static ParagraphNode Paragraph(string text) => new() { Children = [new TextNode { Content = text }] };

    private static TableCell Cell(string text, NodeStyle? style = null, int colSpan = 1, int rowSpan = 1) =>
        new() { Content = [new TextNode { Content = text }], Style = style, ColSpan = colSpan, RowSpan = rowSpan };

    private static DocumentModel Blocks() => new DocumentBuilder().Title("Blocks").Page(p =>
    {
        p.Add(new ContainerNode
        {
            Style = new NodeStyle { BackgroundColor = "#F2F2F2", BorderColor = "#999999", BorderWidth = 1, PaddingTop = 6, PaddingBottom = 6, PaddingLeft = 8, PaddingRight = 8, MarginBottom = 10 },
            Children = [Paragraph("A framed container with padding."), Paragraph(Prose)],
        });
        p.Add(new ParagraphNode { Style = new NodeStyle { MarginLeft = 20, MarginRight = 20 }, Children = [new TextNode { Content = "Indented both sides." }] });
        p.HorizontalRule();
        p.Add(new HorizontalRuleNode { Thickness = 2, Style = new NodeStyle { BorderColor = "#C00000" } });
        p.Spacer(30);
        p.Add(Paragraph("After a 30 pt spacer."));
        p.Add(new ContainerNode { Style = new NodeStyle { Color = "#1F4E79", FontSize = 14 }, Children = [Paragraph("Style inherited from the container.")] });
    }).Build();

    private static DocumentModel Navigation() => new DocumentBuilder().Title("Navigation").Page(p =>
    {
        p.Toc(maxLevel: 2, title: "Contents");
        p.Heading("Chapter one", 1);
        p.Paragraph(new TextNode { Content = "A statement that needs a note" }, new FootnoteNode { Content = "The note, at the foot of the page." }, new TextNode { Content = " and continues." });
        p.Hyperlink("https://pragmatic.design", "A link to the site");
        p.Heading("Section one point one", 2);
        p.Bookmark("anchor", new TextNode { Content = "A bookmarked paragraph." });
        p.PageBreak();
        p.Heading("Chapter two", 1);
        p.Text("On the second page.");
    }).Build();

    private static DocumentModel Fields() => new DocumentBuilder().Title("Fields").Page(p =>
    {
        p.Header(new TextNode { Content = "Running header", Style = new NodeStyle { TextAlign = TextAlign.Right } });
        p.Footer(new ParagraphNode
        {
            Style = new NodeStyle { TextAlign = TextAlign.Center },
            Children = [new TextNode { Content = "Page " }, new FieldNode { FieldType = FieldType.Page }, new TextNode { Content = " of " }, new FieldNode { FieldType = FieldType.NumPages }],
        });
        for (var i = 1; i <= 60; i++)
            p.Paragraph(new TextNode { Content = $"Line {i.ToString(CultureInfo.InvariantCulture)} of a document long enough for two pages." });
    }).Build();

    private static DocumentModel Images() => new DocumentBuilder().Title("Images").Page(p =>
    {
        // PNG only: the native engine read every resource as a PNG. A JPEG is the managed engine's own (ImageTests).
        p.Text("A PNG with transparency, at its own width, at a given width, and stretched to a given box.");
        p.Image("resource:png");
        p.Image("resource:png", width: 120);
        p.Image("resource:png", width: 20, height: 15);
    }).Build();

    private static DocumentModel LongTable() => new DocumentBuilder().Title("Long table").Page(p => p.Table(t =>
    {
        t.Column(15).Column(null).Column(25, TextAlign.Right);
        t.HeaderRow("#", "Line", "Amount");
        for (var i = 1; i <= 80; i++)
            t.Row(i.ToString(CultureInfo.InvariantCulture), $"Line item {i} of the quarterly shipment", (i * 9.5m).ToString("0.00", CultureInfo.InvariantCulture));
    })).Build();
}
