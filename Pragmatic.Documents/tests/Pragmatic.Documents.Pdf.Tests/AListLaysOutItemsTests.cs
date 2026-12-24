using Pragmatic.Documents.Model;
using Pragmatic.Testing.Assertions;
using Pragmatic.Testing.Visual;

namespace Pragmatic.Documents.Pdf.Tests;

/// <summary>
///     A list as the native engine laid it out: every item on a line of its own, the markers in a column as wide as
///     the widest, and the text half an em after it, so a two-digit number does not run into its item.
/// </summary>
public sealed class AListLaysOutItemsTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private const int DotsPerInch = 144;

    [Fact]
    public void Render_BulletList_EveryItemOnItsOwnBandOfInk()
    {
        var model = new DocumentBuilder().Page(p => p.Add(new ListNode
        {
            Items = [Item("First bullet"), Item("Second bullet"), Item("Third bullet")],
        })).Build();

        var page = PdfPageRasterizer.Render(PdfRenderer.Render(model), 0, DotsPerInch);

        Bands(page).Should().HaveCount(3, "three items are three lines that do not touch");
    }

    [Fact]
    public void Render_TwelveNumberedItems_TheTenthNumberStandsApartFromItsText()
    {
        var model = new DocumentBuilder().Page(p => p.Add(new ListNode
        {
            Ordered = true,
            Items = [.. Enumerable.Range(1, 12).Select(i => Item($"Numbered item {i}"))],
        })).Build();

        var page = PdfPageRasterizer.Render(PdfRenderer.Render(model), 0, DotsPerInch);
        var bands = Bands(page);
        bands.Should().HaveCount(12);

        // At 144 dpi the blank between two words of 11 pt Noto Sans, side bearings included, is 9 pixels; half an
        // em after the marker is 18, as in the ninth item.
        var (top, bottom) = bands[9];
        output.WriteLine($"Widest gap in the tenth item: {WidestGap(page, top, bottom)}; in the ninth: {WidestGap(page, bands[8].Top, bands[8].Bottom)}");
        WidestGap(page, top, bottom).Should().BeGreaterThan(12, "the marker \"10.\" is half an em from its text, wider than any space");
    }

    private static ListItem Item(string text) => new() { Content = [new TextNode { Content = text }] };

    private static bool Inked(RgbaImage image, int x, int y) => image.Pixels[(y * image.Width + x) * 4] < 128;

    /// <summary>The runs of rows with ink, top to bottom.</summary>
    private static List<(int Top, int Bottom)> Bands(RgbaImage image)
    {
        var bands = new List<(int, int)>();
        var start = -1;
        for (var y = 0; y < image.Height; y++)
        {
            var inked = false;
            for (var x = 0; x < image.Width && !inked; x++)
                inked = Inked(image, x, y);
            if (inked && start < 0)
                start = y;
            else if (!inked && start >= 0)
            {
                bands.Add((start, y));
                start = -1;
            }
        }

        return bands;
    }

    /// <summary>The widest run of blank columns between the first and the last ink of a band.</summary>
    private static int WidestGap(RgbaImage image, int top, int bottom)
    {
        var widest = 0;
        var run = 0;
        var seen = false;
        for (var x = 0; x < image.Width; x++)
        {
            var inked = false;
            for (var y = top; y < bottom && !inked; y++)
                inked = Inked(image, x, y);
            if (inked)
            {
                if (seen)
                    widest = Math.Max(widest, run);
                seen = true;
                run = 0;
            }
            else
            {
                run++;
            }
        }

        return widest;
    }
}
