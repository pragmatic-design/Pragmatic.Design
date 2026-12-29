using System.Text;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;
using Xunit.Abstractions;
using static Pragmatic.Pdf.Tests.Rendering.PaintFiles;
using static Pragmatic.Pdf.Tests.Rendering.RenderFiles;

namespace Pragmatic.Pdf.Tests.Rendering;

/// <summary>
///     Tiling patterns (ISO 32000-1 §8.7.3.3) drawn as PDFium draws them: coloured and uncoloured, placed by a matrix that
///     turns them, with a cell larger than its step, and stroking a line.
/// </summary>
/// <remarks>
///     A tile is drawn once and repeated, its pixels mixed where they fall between the device's, so the edges of its shapes
///     smooth over a pixel where PDFium draws each copy of the cell itself. Measured on 2026-12-29: the turned pattern, whose
///     tile never lines up with the device's pixels, within a mean of 1.96 and 3.74 in its worst square; the others under
///     0.2. The limits leave room for that smoothing, not for a shape out of place.
/// </remarks>
public class TilingPatternTests(ITestOutputHelper output)
{
    private const double MeanLimit = 2.5;
    private const double TileLimit = 6;

    [Fact]
    public void A_coloured_tiling_pattern_fills_a_shape_with_copies_of_its_cell()
    {
        // A 20-point cell: a red square in its lower left, a blue bar across its top.
        var pdf = PatternPage("/Pattern cs /P0 scn 10 10 180 80 re f", file => Tiling(file, "1 0 0 rg 0 0 10 10 re f 0 0 1 rg 0 15 20 3 re f", paintType: 1));

        using var image = Render(pdf);

        // The pattern's space is the page's: user (25, 25) is 5 points into a cell both ways, in the red square; (35, 25)
        // is past it.
        AssertPixel(image, 25, 75, 255, 0, 0, tolerance: 8);
        AssertPixel(image, 35, 75, 255, 255, 255, tolerance: 8);
        AssertWhite(image, 5, 50);
        PdfiumColours.AssertLikePdfium(pdf, "tiling-coloured", output, MeanLimit, TileLimit);
    }

    [Fact]
    public void An_uncoloured_tiling_pattern_paints_its_cell_in_the_colour_it_is_selected_with()
    {
        // The cell asks for red; an uncoloured pattern ignores it and paints in the green of scn.
        var pdf = PatternPage("/Cs0 cs 0 0.6 0 /P0 scn 10 10 180 80 re f", file => Tiling(file, "1 0 0 rg 0 0 10 10 re f", paintType: 2),
            new PdfArray().Add(PdfNames.Of("Pattern")).Add(PdfNames.Of("DeviceRGB")));

        using var image = Render(pdf);

        AssertPixel(image, 25, 75, 0, 153, 0, tolerance: 8);
        PdfiumColours.AssertLikePdfium(pdf, "tiling-uncoloured", output, MeanLimit, TileLimit);
    }

    [Fact]
    public void A_tiling_pattern_turned_by_its_matrix_draws_as_PDFium_draws_it()
    {
        var pdf = PatternPage("/Pattern cs /P0 scn 10 10 180 80 re f",
            file => Tiling(file, "1 0 0 rg 0 0 10 10 re f 0 0 1 rg 10 10 10 10 re f", paintType: 1, matrix: Numbers(0.866, 0.5, -0.5, 0.866, 3, 7)));

        PdfiumColours.AssertLikePdfium(pdf, "tiling-turned", output, MeanLimit, TileLimit);
    }

    [Fact]
    public void A_cell_larger_than_its_step_overlaps_its_neighbours()
    {
        // A disc of radius 12 every 20 points: each copy reaches into the next.
        const string disc = "0 0.5 1 rg 22 10 m 22 16.6 16.6 22 10 22 c 3.4 22 -2 16.6 -2 10 c -2 3.4 3.4 -2 10 -2 c 16.6 -2 22 3.4 22 10 c f";
        var pdf = PatternPage("/Pattern cs /P0 scn 10 10 180 80 re f", file => Tiling(file, disc, paintType: 1, box: Numbers(-2, -2, 22, 22)));

        PdfiumColours.AssertLikePdfium(pdf, "tiling-overlap", output, MeanLimit, TileLimit);
    }

    [Fact]
    public void A_tiling_pattern_strokes_a_line()
    {
        var pdf = PatternPage("/Pattern CS /P0 SCN 12 w 20 50 m 180 50 l S", file => Tiling(file, "1 0 0 rg 0 0 5 10 re f 0 1 0 rg 5 0 5 10 re f", paintType: 1,
            box: Numbers(0, 0, 10, 10), step: 10));

        using var image = Render(pdf);

        AssertWhite(image, 100, 40);
        Assert.True(TextFiles.Count(image, 255, 0, 0) > 500, "The line's red stripes are drawn.");
        PdfiumColours.AssertLikePdfium(pdf, "tiling-stroke", output, MeanLimit, TileLimit);
    }

    private static byte[] PatternPage(string content, Func<PdfFileWriter, PdfReference> pattern, PdfArray? space = null) =>
        Page(content, file =>
        {
            var resources = Resource("Pattern", "P0", new PdfIndirect(pattern(file)));
            if (space is not null)
                resources.Set("ColorSpace", new PdfDictionary().Set("Cs0", space));
            return resources;
        });

    private static PdfReference Tiling(PdfFileWriter file, string cell, int paintType, PdfArray? matrix = null, PdfArray? box = null, double step = 20)
    {
        var dictionary = new PdfDictionary().Set("PatternType", 1).Set("PaintType", paintType).Set("TilingType", 1)
            .Set("BBox", box ?? Numbers(0, 0, 20, 20)).Set("XStep", step).Set("YStep", step).Set("Resources", new PdfDictionary());
        if (matrix is not null)
            dictionary.Set("Matrix", matrix);
        return file.WriteStream(dictionary, Encoding.ASCII.GetBytes(cell));
    }
}
