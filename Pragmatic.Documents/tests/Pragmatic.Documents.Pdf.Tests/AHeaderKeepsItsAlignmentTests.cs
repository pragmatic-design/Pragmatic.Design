using Pragmatic.Documents.Model;
using Pragmatic.Testing.Assertions;
using Pragmatic.Testing.Visual;

namespace Pragmatic.Documents.Pdf.Tests;

/// <summary>
///     A header or footer is laid out as the body is: each node a block, with its own alignment. The native
///     engine drew a right-aligned header at the right margin and a centred footer in the middle, and so
///     must the managed one.
/// </summary>
public sealed class AHeaderKeepsItsAlignmentTests
{
    private const int DotsPerInch = 72;

    [Fact]
    public void Render_RightAlignedHeaderAndCentredFooter_InkWhereTheirAlignmentPutsIt()
    {
        var model = new DocumentBuilder().Page(p =>
        {
            p.Header(new TextNode { Content = "Running header", Style = new NodeStyle { TextAlign = TextAlign.Right } });
            p.Footer(new ParagraphNode
            {
                Style = new NodeStyle { TextAlign = TextAlign.Center },
                Children = [new TextNode { Content = "Page " }, new FieldNode { FieldType = FieldType.Page }],
            });
            p.Text("Body.");
        }).Build();

        var page = PdfPageRasterizer.Render(PdfRenderer.Render(model), 0, DotsPerInch);

        // At 72 dpi a pixel is a point.
        var rightMargin = page.Width - model.Margins.Right * 72 / 25.4;
        var (headerLeft, headerRight) = Ink(page, 0, (int)(model.Margins.Top * 72 / 25.4) - 1);
        var (footerLeft, footerRight) = Ink(page, page.Height - (int)(model.Margins.Bottom * 72 / 25.4) + 1, page.Height);
        Math.Abs(headerRight - rightMargin).Should().BeLessThan(4, "a right-aligned header ends at the right margin");
        headerLeft.Should().BeGreaterThan(page.Width / 2, "a right-aligned header starts past the middle");
        Math.Abs((footerLeft + footerRight) / 2.0 - page.Width / 2.0).Should().BeLessThan(4, "a centred footer is centred on the page");
    }

    /// <summary>The leftmost and rightmost columns with a dark pixel between two rows.</summary>
    private static (int Left, int Right) Ink(RgbaImage image, int top, int bottom)
    {
        var left = int.MaxValue;
        var right = -1;
        for (var y = top; y < bottom; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                if (image.Pixels[(y * image.Width + x) * 4] >= 128)
                    continue;
                left = Math.Min(left, x);
                right = Math.Max(right, x);
            }
        }

        right.Should().BeGreaterThan(-1, $"rows {top} to {bottom} carry text");
        return (left, right);
    }
}
