using Pragmatic.Documents.Model;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Outline;

namespace Pragmatic.Documents.Pdf.Tests;

/// <summary>
///     Merge and split keep what the pages carry, read back by PdfPig: the text in order, the first
///     document's information, the outlines joined and pointing at the right pages, the named
///     destinations whose pages were kept, and pages from other producers and encrypted files.
/// </summary>
public class AMergeKeepsWhatThePagesCarryTests
{
    private static readonly PdfRenderOptions Fixed = new() { Now = new DateTimeOffset(2026, 10, 18, 12, 0, 0, TimeSpan.Zero), PreferPackagedFonts = true };

    private static byte[] Titled(string title, int pages)
    {
        var builder = new DocumentBuilder().Title(title);
        for (var i = 1; i <= pages; i++)
        {
            var n = i;
            builder.Page(p =>
            {
                p.Heading($"{title} - Page {n}", 1);
                p.Paragraph(new TextNode { Content = $"Body of {title} page {n}." });
            });
        }

        return PdfRenderer.Render(builder.Build(), options: Fixed);
    }

    private static byte[] Fixture(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    [Fact]
    public void Merge_TwoDocuments_KeepsTextOrderOutlinesAndTheFirstInformation()
    {
        var merged = PdfOperations.Merge(Titled("Doc1", 2), Titled("Doc2", 3));

        using var document = PdfDocument.Open(merged);
        Assert.Equal(5, document.NumberOfPages);
        Assert.Contains("Doc1 - Page 2", document.GetPage(2).Text, StringComparison.Ordinal);
        Assert.Contains("Doc2 - Page 1", document.GetPage(3).Text, StringComparison.Ordinal);
        Assert.Contains("Doc2 - Page 3", document.GetPage(5).Text, StringComparison.Ordinal);
        Assert.Equal("Doc1", document.Information.Title);

        Assert.True(document.TryGetBookmarks(out var bookmarks), "no outline in the merged file");
        Assert.Equal(5, bookmarks.Roots.Count);
        Assert.Equal("Doc1 - Page 1", bookmarks.Roots[0].Title);
        Assert.Equal("Doc2 - Page 3", bookmarks.Roots[4].Title);
        Assert.Equal(5, Assert.IsType<DocumentBookmarkNode>(bookmarks.Roots[4]).PageNumber);
    }

    [Fact]
    public void Merge_FilesOfOtherProducersAndEncryptedOnes_TakesEveryPage()
    {
        var merged = PdfOperations.Merge(Fixture("typst-1000.pdf"), Fixture("migradoc-1000.pdf"), Fixture("sample-aes-256.pdf"), Fixture("sample-objstm.pdf"));

        Assert.Equal(72u + 28 + 4 + 4, PdfOperations.GetPageCount(merged));
        using var document = PdfDocument.Open(merged);
        Assert.Equal(108, document.NumberOfPages);
        Assert.Contains("SKU-00001", document.GetPage(1).Text, StringComparison.Ordinal);
        Assert.Contains("Introduction", document.GetPage(101).Text, StringComparison.Ordinal);
        Assert.Contains("Introduction", document.GetPage(105).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Split_ARange_KeepsItsTextAndTheInformation()
    {
        var range = PdfOperations.Split(Titled("Split", 5), 2, 4);

        using var document = PdfDocument.Open(range);
        Assert.Equal(3, document.NumberOfPages);
        Assert.Contains("Split - Page 2", document.GetPage(1).Text, StringComparison.Ordinal);
        Assert.Contains("Split - Page 4", document.GetPage(3).Text, StringComparison.Ordinal);
        Assert.Equal("Split", document.Information.Title);
    }

    [Fact]
    public void Split_OnePage_KeepsOnlyTheNamedDestinationsOnIt()
    {
        var model = new DocumentBuilder().Page(p =>
        {
            p.Bookmark("start", new TextNode { Content = "Start" });
            p.PageBreak();
            p.Bookmark("middle", new TextNode { Content = "Middle" });
            p.PageBreak();
            p.Bookmark("end", new TextNode { Content = "End" });
        }).Build();

        var middle = PdfOperations.Split(PdfRenderer.Render(model, options: Fixed), 2, 2);

        var reader = PdfDocumentReader.Open(middle);
        var dests = reader.Get<PdfDictionary>(reader.Catalog, "Dests");
        Assert.NotNull(dests);
        Assert.NotNull(dests["middle"]);
        Assert.Null(dests["start"]);
        Assert.Null(dests["end"]);
    }
}
