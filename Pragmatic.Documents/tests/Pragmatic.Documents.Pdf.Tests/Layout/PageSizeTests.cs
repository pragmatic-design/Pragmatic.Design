using Pragmatic.Documents.Model;
using UglyToad.PdfPig;

namespace Pragmatic.Documents.Pdf.Tests.Layout;

/// <summary>
///     Each page of the model keeps the size and orientation it declares, read back by PdfPig: the native engine
///     used the document's size for every page, so the reference set cannot cover this and it is asserted here.
/// </summary>
public class PageSizeTests
{
    [Fact]
    public void Render_PagesOfDifferentSizes_GivesEachPageItsOwnMediaBox()
    {
        var model = new DocumentModel
        {
            PageSize = PageSize.A4,
            Pages =
            [
                new DocumentPage { PageSize = PageSize.A5, Content = [new TextNode { Content = "A5" }] },
                new DocumentPage { Orientation = PageOrientation.Landscape, Content = [new TextNode { Content = "A4 landscape" }] },
                new DocumentPage { PageSize = PageSize.Letter, Content = [new TextNode { Content = "Letter" }] },
            ],
        };

        using var document = PdfDocument.Open(PdfRenderer.Render(model));

        Assert.Equal(3, document.NumberOfPages);
        AssertSize(document.GetPage(1), 148 * 72 / 25.4, 210 * 72 / 25.4);
        AssertSize(document.GetPage(2), 297 * 72 / 25.4, 210 * 72 / 25.4);
        AssertSize(document.GetPage(3), 612, 792);
    }

    private static void AssertSize(UglyToad.PdfPig.Content.Page page, double width, double height)
    {
        Assert.Equal(width, page.MediaBox.Bounds.Width, 1);
        Assert.Equal(height, page.MediaBox.Bounds.Height, 1);
    }
}
