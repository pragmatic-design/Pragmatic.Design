using Pragmatic.Documents.Model;
using Pragmatic.Testing.Assertions;
using Pragmatic.Testing.Visual;

namespace Pragmatic.Documents.Pdf.Tests;

/// <summary>
///     A table's grid line is one stroke on the line between two cells, as Typst draws it and the native engine did:
///     the edge two cells share is not stroked once inside each of them, which drew it twice as thick as the table's
///     outer edge.
/// </summary>
public sealed class ATableGridLineIsOneStrokeTests
{
    // A point is four pixels: the default stroke, 1 pt, is a run of about four dark rows.
    private const int DotsPerInch = 288;

    [Fact]
    public void Render_DefaultTable_EveryGridLineAsThickAsTheOuterEdge()
    {
        var model = new DocumentBuilder().Page(p => p.Table(t =>
        {
            t.Column(null);
            t.Row("A");
            t.Row("B");
            t.Row("C");
        })).Build();

        var page = PdfPageRasterizer.Render(PdfRenderer.Render(model), 0, DotsPerInch);

        // Down a column inside the table, right of the text: only the horizontal grid lines are inked there.
        var x = page.Width / 2;
        var runs = DarkRuns(page, x);
        runs.Should().HaveCount(4, "three rows have four horizontal lines");
        foreach (var run in runs)
            run.Should().BeLessThanOrEqualTo(5, "each line is one stroke of 1 pt");
    }

    private static List<int> DarkRuns(RgbaImage image, int x)
    {
        var runs = new List<int>();
        var run = 0;
        for (var y = 0; y < image.Height; y++)
        {
            if (image.Pixels[(y * image.Width + x) * 4] < 128)
            {
                run++;
            }
            else if (run > 0)
            {
                runs.Add(run);
                run = 0;
            }
        }

        return runs;
    }
}
