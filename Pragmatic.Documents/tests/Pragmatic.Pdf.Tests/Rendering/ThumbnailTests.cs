using Pragmatic.Imaging.Codecs.Png;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;

namespace Pragmatic.Pdf.Tests.Rendering;

/// <summary>
///     Previews of a whole document: one PNG a page, in order, each within the square asked for with its proportions and its
///     rotation kept, and each the same image as that page rendered at that size.
/// </summary>
public class ThumbnailTests
{
    [Fact]
    public void Every_page_is_previewed_within_the_square_in_order()
    {
        var document = Open(Sheets(3));
        document.RotatePages(90, [2]);

        var previews = Ok(document.RenderThumbnails(64));

        Assert.Equal(3, previews.Count);
        var sizes = previews.Select(png =>
        {
            using var image = PngDecoder.Decode(png);
            return (image.Width, image.Height);
        }).ToArray();
        Assert.Equal([(45, 64), (64, 45), (45, 64)], sizes);
        for (var page = 1; page <= 3; page++)
        {
            using var preview = PngDecoder.Decode(previews[page - 1]);
            using var rendered = Ok(document.RenderPage(page, new PdfPageRenderOptions { Width = 64, Height = 64 }));
            TextFiles.AssertSameImage(rendered, preview, tolerance: 0);
        }
    }

    [Fact]
    public void A_size_that_is_not_positive_is_refused()
    {
        var document = Open(Sheets(1));

        Assert.Throws<ArgumentOutOfRangeException>(() => document.RenderThumbnails(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.RenderThumbnails(-1));
    }
}
