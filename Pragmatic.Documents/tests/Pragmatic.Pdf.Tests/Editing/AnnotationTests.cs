using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Tests.Opening;
using Pragmatic.Pdf.Tests.Reading;
using Pragmatic.Pdf.Writing;
using UglyToad.PdfPig.Annotations;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;

namespace Pragmatic.Pdf.Tests.Editing;

/// <summary>
///     Annotations added, listed and removed: what the library lists back against what PdfPig finds, another producer's
///     annotations kept when adding, and links that point at the pages they name.
/// </summary>
public class AnnotationTests
{
    private static readonly PdfAnnotation[] Five =
    [
        new() { Page = 1, Bounds = new PdfRectangle(72, 700, 92, 720), Contents = "Check this figure", Author = "Reviewer" },
        new() { Page = 1, Bounds = new PdfRectangle(72, 640, 300, 655), Kind = PdfAnnotationKind.Highlight, Contents = "Important", Color = PdfColor.Parse("#FFFF00") },
        new() { Page = 2, Bounds = new PdfRectangle(100, 100, 300, 200), Kind = PdfAnnotationKind.Rectangle, Color = PdfColor.Parse("#FF0000") },
        new() { Page = 2, Bounds = new PdfRectangle(72, 50, 200, 65), Kind = PdfAnnotationKind.Link, Uri = new Uri("https://example.test/doc") },
        new() { Page = 3, Bounds = new PdfRectangle(72, 50, 200, 65), Kind = PdfAnnotationKind.Link, TargetPage = 1 },
    ];

    [Fact]
    public void Annotations_are_added_listed_and_removed()
    {
        var three = Sheets(3);
        var document = Open(three);
        Assert.Empty(Ok(document.ReadAnnotations()));
        Ok(document.AddAnnotations(Five));

        var infos = Ok(document.ReadAnnotations());
        Assert.Equal(["Text", "Highlight", "Square", "Link", "Link"], infos.Select(i => i.Subtype));
        Assert.Equal([1, 1, 2, 2, 3], infos.Select(i => i.Page));
        Assert.Equal(("Check this figure", "Reviewer"), (infos[0].Contents, infos[0].Author));
        Assert.Equal(new PdfRectangle(72, 640, 300, 655), infos[1].Bounds);
        Assert.Equal(new Uri("https://example.test/doc"), infos[3].Uri);
        Assert.Equal(1, infos[4].TargetPage);

        var annotated = Ok(document.SaveIncremental());
        Assert.True(annotated.AsSpan().StartsWith(three));
        using (var pig = UglyToad.PdfPig.PdfDocument.Open(annotated))
        {
            var first = pig.GetPage(1).GetAnnotations().ToList();
            Assert.Equal([AnnotationType.Text, AnnotationType.Highlight], first.Select(a => a.Type));
            Assert.Equal("Check this figure", first[0].Content);
            Assert.Equal([AnnotationType.Square, AnnotationType.Link], pig.GetPage(2).GetAnnotations().Select(a => a.Type));
            Assert.Single(pig.GetPage(3).GetAnnotations());
        }

        // Opened again, the file lists the same; a removal picks by what the list says.
        var reopened = Open(annotated);
        Assert.Equal(infos, Ok(reopened.ReadAnnotations()));
        Assert.Equal(2, Ok(reopened.RemoveAnnotations(a => a.Subtype == "Highlight" || a.Page == 3)));
        Assert.Equal(["Text", "Square", "Link"], Ok(reopened.ReadAnnotations()).Select(i => i.Subtype));
        using (var pig = UglyToad.PdfPig.PdfDocument.Open(Ok(reopened.SaveIncremental())))
            Assert.Empty(pig.GetPage(3).GetAnnotations());
    }

    [Fact]
    public void Another_producer_s_annotations_are_listed_and_kept_when_adding()
    {
        var form = ReaderTests.Bytes("form-pymupdf.pdf");
        var document = Open(form);
        var existing = Ok(document.ReadAnnotations());
        using var pig = UglyToad.PdfPig.PdfDocument.Open(form);
        Assert.Equal(pig.GetPages().Sum(p => p.GetAnnotations().Count()), existing.Count);
        Assert.NotEmpty(existing);
        Assert.All(existing, a => Assert.Equal("Widget", a.Subtype));

        Ok(document.AddAnnotations([new PdfAnnotation { Page = 1, Bounds = new PdfRectangle(0, 0, 10, 10), Contents = "note" }]));
        var after = Ok(Open(Ok(document.SaveIncremental())).ReadAnnotations());
        Assert.Equal([.. existing, after[^1]], after);
        Assert.Equal("Text", after[^1].Subtype);
    }

    [Fact]
    public void A_link_to_a_page_follows_the_page_when_pages_move()
    {
        var document = Open(Sheets(3));
        Ok(document.AddAnnotations([new PdfAnnotation { Page = 1, Bounds = new PdfRectangle(72, 50, 200, 65), Kind = PdfAnnotationKind.Link, TargetPage = 3 }]));
        document.ArrangePages([3, 1]);
        var link = Assert.Single(Ok(document.ReadAnnotations()));
        Assert.Equal((2, 1), (link.Page, link.TargetPage));
        var saved = Assert.Single(Ok(Open(Ok(document.Save())).ReadAnnotations()));
        Assert.Equal((2, 1), (saved.Page, saved.TargetPage));
    }

    [Fact]
    public void A_part_read_after_opening_that_goes_past_a_limit_is_an_error_and_changes_nothing()
    {
        // The page's annotations are a separate object, read only when an operation reaches them: nested past the limit.
        using var output = new MemoryStream();
        using (var writer = new PdfDocumentWriter(output))
        {
            var annots = writer.File.Write(TestFiles.Nested(10));
            writer.AddPage(new PdfDictionary().Set("MediaBox", PdfArray.OfNumbers(0, 0, 595, 842)).Set("Annots", annots));
            writer.Finish();
        }

        var opened = PdfDocument.Open(output.ToArray(), new PdfOpenOptions { Limits = new PdfReadLimits { MaxObjectDepth = 5 } });
        Assert.True(opened.IsSuccess, "opening reads the page tree, not the annotations");
        var document = opened.Value;

        var read = document.ReadAnnotations();
        Assert.True(read.IsFailure);
        Assert.Equal((PdfReadLimit.ObjectDepth, "PDF_LIMIT_EXCEEDED"), (read.Error.Limit, read.Error.Code));
        var added = document.AddAnnotations([new PdfAnnotation { Page = 1, Bounds = new PdfRectangle(0, 0, 10, 10) }]);
        Assert.Equal(PdfReadLimit.ObjectDepth, added.Error.Limit);
        Assert.False(document.RemoveAnnotations(_ => true).IsSuccess);

        // Nothing was changed by the operations that failed: the file saved is the file opened.
        Assert.Equal(output.ToArray(), Ok(document.SaveIncremental()));
    }

    [Fact]
    public void An_annotation_that_cannot_be_placed_is_refused_and_changes_nothing()
    {
        var document = Open(Sheets(3));
        Assert.Throws<ArgumentException>(() => document.AddAnnotations([new PdfAnnotation { Page = 1, Bounds = default, Kind = PdfAnnotationKind.Link }]));
        Assert.Throws<ArgumentException>(() => document.AddAnnotations([new PdfAnnotation { Page = 1, Bounds = default, Kind = PdfAnnotationKind.Link, Uri = new Uri("relative", UriKind.Relative) }]));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.AddAnnotations([Five[0], new PdfAnnotation { Page = 4, Bounds = default }]));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.AddAnnotations([new PdfAnnotation { Page = 1, Bounds = default, Kind = PdfAnnotationKind.Link, TargetPage = 9 }]));
        Assert.Empty(Ok(document.ReadAnnotations()));
    }
}
