using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;
using Xunit.Abstractions;
using static Pragmatic.Pdf.Tests.Rendering.PaintFiles;
using static Pragmatic.Pdf.Tests.Rendering.RenderFiles;

namespace Pragmatic.Pdf.Tests.Rendering;

/// <summary>
///     Each of the seven shading types of ISO 32000-1 §8.7.4.5, painted by <c>sh</c>, drawn as PDFium draws it. PDFium
///     evaluates functions and meshes with code that shares nothing with ours, so its drawing is a reference.
/// </summary>
/// <remarks>
///     Measured on 2026-12-29: every page within a mean of 0.40 and 2.1 in its worst square, that one where the radial
///     shading's start circle meets the colours around it; the limits leave room for a step of a gradient, not for a colour.
/// </remarks>
public class ShadingTests(ITestOutputHelper output)
{
    private const double MeanLimit = 1;
    private const double TileLimit = 4;

    [Fact]
    public void An_axial_shading_extended_at_its_start_draws_as_PDFium_draws_it()
    {
        var shading = new PdfDictionary().Set("ShadingType", 2).Set("ColorSpace", "DeviceRGB").Set("Coords", Numbers(40, 0, 160, 30))
            .Set("Function", Exponential([1, 0, 0], [0, 0, 1])).Set("Extend", Booleans(true, false));
        AssertSh(shading, "axial");
    }

    [Fact]
    public void A_radial_shading_between_two_circles_draws_as_PDFium_draws_it()
    {
        // The start circle inside the end circle, off its centre: extended, the start colour fills it and the end colour
        // everything outside the end circle.
        var shading = new PdfDictionary().Set("ShadingType", 3).Set("ColorSpace", "DeviceRGB").Set("Coords", Numbers(80, 50, 10, 105, 45, 45))
            .Set("Function", Exponential([1, 1, 0], [0, 0.5, 0])).Set("Extend", Booleans(true, true));
        AssertSh(shading, "radial");
    }

    [Fact]
    public void An_axial_shading_through_a_stitching_function_draws_as_PDFium_draws_it()
    {
        var function = new PdfDictionary().Set("FunctionType", 3).Set("Domain", Numbers(0, 1)).Set("Bounds", Numbers(0.4))
            .Set("Encode", Numbers(0, 1, 0, 1)).Set("Functions", new PdfArray().Add(Exponential([1, 0, 0], [0, 1, 0])).Add(Exponential([0, 1, 0], [0, 0, 1], 2)));
        var shading = new PdfDictionary().Set("ShadingType", 2).Set("ColorSpace", "DeviceRGB").Set("Coords", Numbers(10, 0, 190, 0))
            .Set("Function", function).Set("Extend", Booleans(true, true));
        AssertSh(shading, "stitching");
    }

    [Fact]
    public void An_axial_shading_of_a_sampled_function_draws_as_PDFium_draws_it()
    {
        AssertSh(file =>
        {
            // Five RGB samples, 4 bits each: red, yellow, green, cyan, blue.
            var function = file.WriteStream(new PdfDictionary().Set("FunctionType", 0).Set("Domain", Numbers(0, 1)).Set("Range", Numbers(0, 1, 0, 1, 0, 1))
                .Set("Size", Numbers(5)).Set("BitsPerSample", 4), [0xF0, 0x0F, 0xF0, 0x0F, 0x00, 0xFF, 0x00, 0xF0, 0x0F]);
            PdfObject shading = new PdfDictionary().Set("ShadingType", 2).Set("ColorSpace", "DeviceRGB").Set("Coords", Numbers(20, 0, 180, 0))
                .Set("Function", function);
            return shading;
        }, "axial-sampled");
    }

    // PDFium is no reference here: for a function of two inputs it adds the change along each input to the sample at the
    // corner below, where §7.10.2 interpolates between the samples, and the far corner of this grid comes out cyan, not
    // white. The colours are worked out from the samples instead.
    [Fact]
    public void A_function_based_shading_of_a_sampled_function_interpolates_between_its_four_samples()
    {
        var pdf = Page("/Sh0 sh", file =>
        {
            // A 2 × 2 grid of RGB samples: red, green on the bottom row, blue, white on the top.
            var function = file.WriteStream(new PdfDictionary().Set("FunctionType", 0).Set("Domain", Numbers(0, 1, 0, 1))
                .Set("Range", Numbers(0, 1, 0, 1, 0, 1)).Set("Size", Numbers(2, 2)).Set("BitsPerSample", 8), [255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 255]);
            return Resource("Shading", "Sh0", new PdfDictionary().Set("ShadingType", 1).Set("ColorSpace", "DeviceRGB").Set("Domain", Numbers(0, 1, 0, 1))
                .Set("Matrix", Numbers(160, 0, 0, 80, 20, 10)).Set("Function", function));
        });

        using var image = Render(pdf);

        // (x, y) of the domain is the page's (20 + 160x, 10 + 80y), the pixel (20 + 160x, 90 - 80y).
        AssertPixel(image, 20, 89, 255, 0, 0, tolerance: 6);
        AssertPixel(image, 179, 10, 255, 255, 255, tolerance: 6);
        AssertPixel(image, 100, 50, 128, 128, 128, tolerance: 4);
        // x = 0.25 along the bottom: a quarter of the way from red to green.
        AssertPixel(image, 60, 89, 191, 64, 0, tolerance: 6);
        AssertWhite(image, 10, 50);
    }

    [Fact]
    public void A_function_based_shading_of_a_PostScript_function_draws_as_PDFium_draws_it()
    {
        AssertSh(file => (PdfObject)new PdfDictionary().Set("ShadingType", 1).Set("ColorSpace", "DeviceRGB").Set("Domain", Numbers(0, 1, 0, 1))
            .Set("Matrix", Numbers(160, 0, 0, 80, 20, 10)).Set("Function", PostScript(file, "{ 2 copy add 2 div }", [0, 1, 0, 1], [0, 1, 0, 1, 0, 1])), "function-postscript");
    }

    [Fact]
    public void A_free_form_triangle_mesh_draws_as_PDFium_draws_it()
    {
        // Two triangles sharing an edge: the second made by a flag 1 from the first's last two vertices.
        var data = Mesh(Fields(Vertex(0, 20, 10, 255, 0, 0), Vertex(0, 100, 90, 0, 255, 0), Vertex(0, 100, 10, 0, 0, 255), Vertex(1, 180, 50, 255, 255, 0)));
        AssertSh(file => file.WriteStream(MeshDictionary(4).Set("BitsPerFlag", 8), data), "mesh-free-form");
    }

    [Fact]
    public void A_lattice_form_triangle_mesh_draws_as_PDFium_draws_it()
    {
        var data = Mesh([
            .. Point(20, 10, 255, 0, 0), .. Point(100, 23.3, 0, 255, 0), .. Point(180, 10, 0, 0, 255),
            .. Point(20, 90, 255, 255, 0), .. Point(100, 72.7, 0, 255, 255), .. Point(180, 90, 255, 0, 255)]);
        AssertSh(file => file.WriteStream(MeshDictionary(5).Set("VerticesPerRow", 3), data), "mesh-lattice");
    }

    [Fact]
    public void A_Coons_patch_mesh_draws_as_PDFium_draws_it()
    {
        var data = Mesh([(0, 1), .. Boundary(), .. Colours()]);
        AssertSh(file => file.WriteStream(MeshDictionary(6).Set("BitsPerFlag", 8), data), "mesh-coons");
    }

    [Fact]
    public void A_tensor_product_patch_mesh_draws_as_PDFium_draws_it()
    {
        // The Coons patch's boundary, with inner points that pull the middle of the patch up and to the left.
        var data = Mesh([(0, 1), .. Boundary(), .. Coordinates(60, 40), .. Coordinates(60, 80), .. Coordinates(120, 70), .. Coordinates(127, 37), .. Colours()]);
        AssertSh(file => file.WriteStream(MeshDictionary(7).Set("BitsPerFlag", 8), data), "mesh-tensor");
    }

    [Fact]
    public void A_shading_with_a_box_paints_only_inside_it()
    {
        var shading = new PdfDictionary().Set("ShadingType", 2).Set("ColorSpace", "DeviceRGB").Set("Coords", Numbers(0, 0, 200, 0))
            .Set("Function", Exponential([1, 0, 0], [0, 0, 1])).Set("Extend", Booleans(true, true)).Set("BBox", Numbers(50, 20, 150, 80));
        var pdf = Page("/Sh0 sh", _ => Resource("Shading", "Sh0", shading));

        using var image = Render(pdf);

        AssertWhite(image, 30, 50);
        AssertWhite(image, 100, 90);
        AssertPixel(image, 100, 50, 128, 0, 127, tolerance: 4);
        PdfiumColours.AssertLikePdfium(pdf, "box", output, MeanLimit, TileLimit);
    }

    [Fact]
    public void A_shading_pattern_fills_a_path_with_its_shading_and_its_background()
    {
        // The pattern's shading reaches only the left half; the background fills the rest of the shape.
        var shading = new PdfDictionary().Set("ShadingType", 2).Set("ColorSpace", "DeviceRGB").Set("Coords", Numbers(0, 0, 100, 0))
            .Set("Function", Exponential([1, 0, 0], [0, 1, 0])).Set("Background", Numbers(0, 0, 1));
        var pattern = new PdfDictionary().Set("PatternType", 2).Set("Shading", shading).Set("Matrix", Numbers(1, 0, 0, 1, 20, 0));
        var pdf = Page("/Pattern cs /P0 scn 10 10 180 80 re f", _ => Resource("Pattern", "P0", pattern));

        using var image = Render(pdf);

        AssertPixel(image, 25, 50, 242, 13, 0, tolerance: 6);
        AssertPixel(image, 170, 50, 0, 0, 255);
        AssertWhite(image, 5, 50);
        PdfiumColours.AssertLikePdfium(pdf, "shading-pattern", output, MeanLimit, TileLimit);
    }

    private void AssertSh(PdfObject shading, string name) => AssertSh(_ => shading, name);

    private void AssertSh(Func<PdfFileWriter, PdfReference> shading, string name) => AssertSh(file => new PdfIndirect(shading(file)), name);

    private void AssertSh(Func<PdfFileWriter, PdfObject> shading, string name) =>
        PdfiumColours.AssertLikePdfium(Page("/Sh0 sh", file => Resource("Shading", "Sh0", shading(file))), name, output, MeanLimit, TileLimit);

    // 16-bit coordinates over the page, 8-bit RGB.
    private static PdfDictionary MeshDictionary(int type) =>
        new PdfDictionary().Set("ShadingType", type).Set("ColorSpace", "DeviceRGB").Set("BitsPerCoordinate", 16).Set("BitsPerComponent", 8)
            .Set("Decode", Numbers(0, 200, 0, 100, 0, 1, 0, 1, 0, 1));

    private static (long, int)[] Vertex(int flag, double x, double y, int r, int g, int b) => [(flag, 1), .. Point(x, y, r, g, b)];

    private static (long, int)[] Point(double x, double y, int r, int g, int b) => [.. Coordinates(x, y), (r, 1), (g, 1), (b, 1)];

    private static (long, int)[] Coordinates(double x, double y) => [((long)Math.Round(x / 200 * 65535), 2), ((long)Math.Round(y / 100 * 65535), 2)];

    private static (long, int)[] Fields(params (long, int)[][] vertices) => [.. vertices.SelectMany(v => v)];

    private static byte[] Mesh((long, int)[] fields) => PaintFiles.Mesh(fields);

    // A square patch with its top and bottom edges bowed outwards, in the stream's order: p00 up the left side to p03, along
    // the top to p33, down the right side to p30, back along the bottom.
    private static (long, int)[] Boundary() =>
    [
        .. Coordinates(20, 10), .. Coordinates(20, 37), .. Coordinates(20, 63), .. Coordinates(20, 90),
        .. Coordinates(73, 100), .. Coordinates(127, 100), .. Coordinates(180, 90),
        .. Coordinates(180, 63), .. Coordinates(180, 37), .. Coordinates(180, 10),
        .. Coordinates(127, 0), .. Coordinates(73, 0),
    ];

    // The corners' colours: red, green, blue, yellow.
    private static (long, int)[] Colours() => [(255, 1), (0, 1), (0, 1), (0, 1), (255, 1), (0, 1), (0, 1), (0, 1), (255, 1), (255, 1), (255, 1), (0, 1)];
}
