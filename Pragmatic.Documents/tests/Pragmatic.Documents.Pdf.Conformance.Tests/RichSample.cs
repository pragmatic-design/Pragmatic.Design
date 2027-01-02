using Pragmatic.Documents.Model;

namespace Pragmatic.Documents.Pdf.Conformance.Tests;

/// <summary>
///     A document with every structure the tagging writes: a table of contents, headings at two levels, a nested list in both
///     kinds, a table with a header row repeated over a page break, an image and a QR code with alternative text, links to a
///     web address and inside the document, footnotes, a running header and footer with the page number.
/// </summary>
internal static class RichSample
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);

    public static PdfResources Resources => new() { ["png"] = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "interlaced.png")) };

    /// <summary>The same image name bound to a JPEG, which has no alpha channel: for PDF/A-1b, which allows no transparency.</summary>
    public static PdfResources OpaqueResources => new() { ["png"] = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "big.jpg")) };

    public static DocumentModel Build(string? alt = "A small interlaced test image")
    {
        var model = new DocumentBuilder()
            .Title("Accessible report")
            .Author("Pragmatic")
            .Subject("A tagged sample")
            .Language("en-GB")
            .CreatedDate(Noon)
            .Page(p =>
            {
                p.Header(new TextNode { Content = "Accessible report" });
                p.Footer(new TextNode { Content = "Page " }, new FieldNode { FieldType = FieldType.Page });
                p.Toc(2, "Contents");
                p.Heading("Introduction", 1);
                p.Paragraph(
                    new TextNode { Content = "This report is read aloud as written, with " },
                    new HyperlinkNode { Href = "https://example.test/accessibility", Children = [new TextNode { Content = "a link to its source" }] },
                    new TextNode { Content = " and a note." },
                    new FootnoteNode { Content = "The note sits at the foot of the page." });
                p.Heading("Lists", 2);
                p.Add(new ListNode
                {
                    Items =
                    [
                        new ListItem { Content = [new TextNode { Content = "First point" }] },
                        new ListItem
                        {
                            Content = [new TextNode { Content = "Second point, with steps" }],
                            SubList = new ListNode
                            {
                                Ordered = true,
                                Items = [new ListItem { Content = [new TextNode { Content = "Step one" }] }, new ListItem { Content = [new TextNode { Content = "Step two" }] }],
                            },
                        },
                    ],
                });
                p.Heading("Figures", 2);
                p.Image("resource:png", width: 30, alt: alt);
                p.Paragraph(new TextNode { Content = "Back to the " }, new HyperlinkNode { Href = "#intro", Children = [new TextNode { Content = "introduction" }] }, new TextNode { Content = "." });
                p.Bookmark("intro");
                p.Barcode("https://example.test/42", BarcodeType.QrCode);
                p.Heading("Figures in a table", 1);
                p.Table(t =>
                {
                    t.Column(30).Column().Column(30).HeaderRow("Item", "Description", "Amount");
                    for (var i = 1; i <= 60; i++)
                        t.Row("Item " + i, "A description of item " + i + " long enough to wrap onto a second line in its column", (i * 12.5).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
                });
            })
            .Build();
        return model;
    }
}
