using Pragmatic.Documents.Model;
using Pragmatic.Documents.Pdf.Layout;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Pragmatic.Documents.Pdf.Tests.Layout;

/// <summary>Row and cell styles through an independent reader: backgrounds, borders, vertical alignment, row spans.</summary>
public class TableStyleTests
{
    private static readonly ManagedPdfRenderOptions Fixed = new() { Now = new DateTimeOffset(2026, 10, 18, 12, 0, 0, TimeSpan.Zero) };

    private const double ContentLeft = 25 * 72 / 25.4;

    private static double Mm(double mm) => mm * 72 / 25.4;

    private static TableCell Cell(string text, NodeStyle? style = null, int rowSpan = 1) => new() { Content = [new TextNode { Content = text }], Style = style, RowSpan = rowSpan };

    [Fact]
    public void A_row_background_fills_its_cells_and_a_cell_s_own_wins()
    {
        var model = new DocumentBuilder().Page(p => p.Table(t => t.Column(40).Column(40).Row(new TableRow
        {
            Style = new NodeStyle { BackgroundColor = "#DDDDDD" },
            Cells = [Cell("Left"), Cell("Right", new NodeStyle { BackgroundColor = "#FF0000" })],
        }))).Build();

        using var document = PdfDocument.Open(ManagedPdfRenderer.Render(model, Fixed));
        var page = document.GetPage(1);
        var gray = Assert.Single(page.Paths, path => path.IsFilled && BlockStyleTests.IsColor(path.FillColor, 0xDDDDDD)).GetBoundingRectangle()!.Value;
        var red = Assert.Single(page.Paths, path => path.IsFilled && BlockStyleTests.IsColor(path.FillColor, 0xFF0000)).GetBoundingRectangle()!.Value;
        Assert.InRange(gray.Left, ContentLeft - 0.1, ContentLeft + 0.1);
        Assert.InRange(gray.Width, Mm(40) - 0.1, Mm(40) + 0.1);
        Assert.InRange(red.Left, ContentLeft + Mm(40) - 0.1, ContentLeft + Mm(40) + 0.1);
        Assert.InRange(red.Width, Mm(40) - 0.1, Mm(40) + 0.1);
    }

    [Fact]
    public void Borders_follow_the_table_s_style_and_a_cell_can_drop_its_own()
    {
        var model = new DocumentBuilder().Page(p => p.Add(new TableNode
        {
            Style = new NodeStyle { BorderColor = "#0000FF", BorderWidth = 0.5 },
            Columns = [new TableColumn { Width = 40 }, new TableColumn { Width = 40 }],
            Rows = [new TableRow { Cells = [Cell("Blue"), Cell("Bare", new NodeStyle { BorderStyle = BorderStyle.None })] }],
        })).Build();

        using var document = PdfDocument.Open(ManagedPdfRenderer.Render(model, Fixed));
        var page = document.GetPage(1);
        var strokes = page.Paths.Where(path => path.IsStroked).ToList();
        var border = Assert.Single(strokes);
        Assert.True(BlockStyleTests.IsColor(border.StrokeColor, 0x0000FF), "the table's border colour");
        var box = border.GetBoundingRectangle()!.Value;
        // The first cell only, the stroke centred on its edge: an edge two cells share is one stroke, not two side by side.
        Assert.Equal(ContentLeft + Mm(40), box.Right, 2);
    }

    [Fact]
    public void Cells_aligned_to_the_middle_and_bottom_sit_lower_than_a_top_one()
    {
        var tall = string.Join(" ", Enumerable.Repeat("tall cell text", 12));
        var model = new DocumentBuilder().Page(p => p.Table(t => t.Column(40).Column(40).Column(40).Row(new TableRow
        {
            Cells = [Cell(tall), Cell("Mid", new NodeStyle { CellVerticalAlign = CellVerticalAlign.Middle }), Cell("Low", new NodeStyle { CellVerticalAlign = CellVerticalAlign.Bottom })],
        }))).Build();

        using var document = PdfDocument.Open(ManagedPdfRenderer.Render(model, Fixed));
        var words = document.GetPage(1).GetWords().ToList();
        var firstLine = words.Where(w => w.Text == "tall").Max(w => w.BoundingBox.Bottom);
        var lastLine = words.Where(w => w.Text is "tall" or "cell" or "text").Min(w => w.BoundingBox.Bottom);
        var mid = Assert.Single(words, w => w.Text == "Mid").BoundingBox.Bottom;
        var low = Assert.Single(words, w => w.Text == "Low").BoundingBox.Bottom;
        Assert.True(mid < firstLine, "the middle cell sits below the first line");
        Assert.True(low < mid, "the bottom cell sits below the middle one");
        Assert.InRange(low, lastLine - 0.5, lastLine + 0.5);
        Assert.InRange(mid, (firstLine + lastLine) / 2 - 11, (firstLine + lastLine) / 2 + 11);
    }

    [Fact]
    public void A_row_span_runs_a_cell_down_the_rows_below_which_leave_its_columns_out()
    {
        var model = new DocumentBuilder().Page(p => p.Add(new TableNode
        {
            Columns = [new TableColumn { Width = 30 }, new TableColumn { Width = 30 }, new TableColumn { Width = 30 }],
            Rows =
            [
                new TableRow { Cells = [Cell("Span", new NodeStyle { BackgroundColor = "#CCFFCC" }, rowSpan: 2), Cell("B1"), Cell("C1")] },
                new TableRow { Cells = [Cell("B2"), Cell("C2")] },
                new TableRow { Cells = [Cell("A3"), Cell("B3"), Cell("C3")] },
            ],
        })).Build();

        using var document = PdfDocument.Open(ManagedPdfRenderer.Render(model, Fixed));
        var page = document.GetPage(1);
        var words = page.GetWords().ToList();
        var inset = 5;
        Assert.InRange(Word("B2").BoundingBox.Left, ContentLeft + Mm(30) + inset - 0.5, ContentLeft + Mm(30) + inset + 0.5);
        Assert.InRange(Word("A3").BoundingBox.Left, ContentLeft + inset - 0.5, ContentLeft + inset + 0.5);
        Assert.InRange(Word("B2").BoundingBox.Bottom, Word("B1").BoundingBox.Bottom - 40, Word("B1").BoundingBox.Bottom - 1);

        // The span's background covers both rows: two fills, one per row, the same colour, touching.
        var fills = page.Paths.Where(path => path.IsFilled && BlockStyleTests.IsColor(path.FillColor, 0xCCFFCC)).Select(path => path.GetBoundingRectangle()!.Value).OrderByDescending(r => r.Top).ToList();
        Assert.Equal(2, fills.Count);
        Assert.InRange(fills[0].Bottom, fills[1].Top - 0.1, fills[1].Top + 0.1);
        Assert.True(fills[1].Bottom <= Word("B2").BoundingBox.Bottom, "the span reaches the second row");

        Word Word(string text) => Assert.Single(words, w => w.Text == text);
    }
}
