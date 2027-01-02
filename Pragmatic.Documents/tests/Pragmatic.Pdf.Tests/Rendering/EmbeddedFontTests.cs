using System.Globalization;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Fonts;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;
using Pragmatic.Testing.Visual;
using Xunit.Abstractions;
using static Pragmatic.Pdf.Tests.Rendering.RenderFiles;
using static Pragmatic.Pdf.Tests.Rendering.TextFiles;

namespace Pragmatic.Pdf.Tests.Rendering;

/// <summary>
///     Text in a font the file embeds, in each form ISO 32000-1 §9.9 allows, drawn as PDFium draws it: the page rendered by
///     both at 144 dpi and compared by the SSIM of their luma. PDFium reads each program with FreeType, a reader that shares
///     nothing with ours, and a font that is embedded draws the same on any machine, so its rendering is a reference.
/// </summary>
/// <remarks>
///     A whole page's SSIM hides one wrong glyph in a line, so each 32-pixel square is held to a limit as well. Measured on
///     2026-12-29 with every glyph starting on a whole pixel (see <see cref="TextPage" />): every form scores 0.999 and at
///     most 27 pixels in a square, those around DejaVu's hyphen, whose edges fall mid-pixel and which FreeType grid-fits by
///     the font's hinting instructions where this renderer, unhinted, smooths them; the Type 1 line with its seac accent left
///     out still scores 0.998, but 151 pixels in the square of the Á, and its flex drawn as straight lines 81 in the square of
///     the hyphen; a CFF seac without its accent fails the same way.
/// </remarks>
public class EmbeddedFontTests(ITestOutputHelper output)
{
    private const int Dpi = 144;
    private const double Threshold = 0.99;
    private const double TileLimit = 60;
    // The Type 1 font draws Á as a seac and - with a flex.
    private const string Line = "Hamburgefonstiv 0123 ÀÉÎõü&? Á-";

    [Fact]
    public void A_simple_TrueType_font_draws_as_PDFium_draws_it()
    {
        var font = DejaVuSans;
        AssertLikePdfium(TextPage(file => Simple(file, "TrueType", "FontFile2", font, OnPixels(WinAnsiWidths(font))), Literal(Line)), "truetype");
    }

    [Fact]
    public void A_composite_TrueType_font_draws_as_PDFium_draws_it()
    {
        var font = DejaVuSans;
        AssertLikePdfium(TextPage(file => Composite(file, "CIDFontType2", "FontFile2", font, 6000, OnPixels(GlyphWidths(font))), GlyphHex(font, Line)), "cid-truetype");
    }

    [Fact]
    public void A_composite_font_on_a_predefined_cmap_draws_as_PDFium_draws_it()
    {
        // 90ms-RKSJ-H: one-byte codes 0x20-0x7D are CIDs 231-324 and 889f is CID 1125; with CIDToGIDMap Identity each CID is
        // a glyph of DejaVu. Read as identity, the six bytes would be three two-byte codes, three other glyphs.
        var font = DejaVuSans;
        AssertLikePdfium(TextPage(file => Composite(file, "CIDFontType2", "FontFile2", font, 6000, OnPixels(GlyphWidths(font)), encoding: "90ms-RKSJ-H"),
            "<41426162889f>"), "cid-predefined-cmap");
    }

    [Fact]
    public void A_bare_CFF_font_draws_as_PDFium_draws_it()
    {
        var widths = OnPixels(WinAnsiWidths(CffOpenType));
        AssertLikePdfium(TextPage(file => Simple(file, "Type1", "FontFile3", BareCff, widths, d => d.Set("Subtype", "Type1C")), Literal(Line)), "type1c");
    }

    [Fact]
    public void A_CFF_accented_glyph_made_by_seac_draws_as_PDFium_draws_it()
    {
        var font = SeacOpenType;
        AssertLikePdfium(TextPage(file => Simple(file, "Type1", "FontFile3", CffTable(font), OnPixels(WinAnsiWidths(font)), d => d.Set("Subtype", "Type1C")),
            "(AÁH ÁÁA)"), "cff-seac");
    }

    [Fact]
    public void An_OpenType_font_with_CFF_outlines_draws_as_PDFium_draws_it()
    {
        var font = CffOpenType;
        AssertLikePdfium(TextPage(file => Simple(file, "TrueType", "FontFile3", font, OnPixels(WinAnsiWidths(font)), d => d.Set("Subtype", "OpenType")), Literal(Line)),
            "opentype");
    }

    [Fact]
    public void A_CID_keyed_CFF_font_draws_as_PDFium_draws_it()
    {
        // The line's glyphs as a CID-keyed CFF whose CIDs are their order in the subset: PDFium reads it, not our writer, so
        // the subsetter making the fixture does not make the reference.
        var font = TrueTypeFont.Parse(CffOpenType);
        var glyphs = new List<ushort> { 0 };
        foreach (var c in Line.Distinct())
            glyphs.Add(font.GlyphId(c));
        var program = font.Cff.Subset(glyphs);
        var shown = "<" + string.Concat(Line.Select(c => (glyphs.IndexOf(font.GlyphId(c), 1)).ToString("X4", CultureInfo.InvariantCulture))) + ">";
        AssertLikePdfium(TextPage(file => Composite(file, "CIDFontType0", "FontFile3", program, glyphs.Count - 1,
            OnPixels(cid => font.AdvanceWidth(glyphs[cid]) * 1000.0 / font.UnitsPerEm), d => d.Set("Subtype", "CIDFontType0C")), shown), "cidfonttype0c");
    }

    [Fact]
    public void A_CID_to_glyph_map_on_an_OpenType_CIDFontType0_picks_the_glyphs()
    {
        // CIDs 1 to n through the map are the word's glyphs: the page draws as the same font shown by glyph id directly.
        var font = TrueTypeFont.Parse(CffOpenType);
        var glyphs = "Hamburg".Select(c => font.GlyphId(c)).ToArray();
        var map = new byte[(glyphs.Length + 1) * 2];
        for (var cid = 1; cid <= glyphs.Length; cid++)
            (map[cid * 2], map[cid * 2 + 1]) = ((byte)(glyphs[cid - 1] >> 8), (byte)glyphs[cid - 1]);
        var byCid = "<" + string.Concat(Enumerable.Range(1, glyphs.Length).Select(cid => cid.ToString("X4", CultureInfo.InvariantCulture))) + ">";
        var byGlyph = "<" + string.Concat(glyphs.Select(glyph => glyph.ToString("X4", CultureInfo.InvariantCulture))) + ">";

        byte[] Pdf(string shown, byte[]? cidToGid) => TextPage(file => Composite(file, "CIDFontType0", "FontFile3", CffOpenType, font.GlyphCount,
            _ => 600, d => d.Set("Subtype", "OpenType"), cidToGidMap: cidToGid), shown);

        using var mapped = Render(Pdf(byCid, map));
        using var direct = Render(Pdf(byGlyph, null));
        Assert.Equal(direct.Height, mapped.Height);
        for (var y = 0; y < direct.Height; y++)
            Assert.True(direct.Row(y).SequenceEqual(mapped.Row(y)), $"row {y} differs");
    }

    [Fact]
    public void A_Type1_font_draws_as_PDFium_draws_it()
    {
        var program = Type1Program;
        var eexec = program.AsSpan().IndexOf("eexec "u8) + 6;
        var zeros = program.AsSpan().IndexOf("0000000000"u8);
        AssertLikePdfium(TextPage(file => Simple(file, "Type1", "FontFile", program, OnPixels(WinAnsiWidths(CffOpenType)),
            d => d.Set("Length1", eexec).Set("Length2", zeros - eexec).Set("Length3", program.Length - zeros)), Literal(Line)), "type1");
    }

    private static string Literal(string text) => "(" + text.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)") + ")";

    // At 50 points and 144 dpi a unit of the em is 0.1 pixel: with every width a multiple of 10, each glyph starts on a whole
    // pixel, where PDFium puts it too (it rounds a glyph's origin to the pixel; this renderer keeps it where the text puts it).
    private static byte[] TextPage(Func<PdfFileWriter, PdfReference> font, string shown) =>
        Page($"BT /F1 50 Tf 10 80 Td {shown} Tj 0 -60 Td 1 0 0 rg {shown} Tj ET", file => Fonts(("F1", font(file))), width: 1000, height: 130);

    private static Func<int, double> OnPixels(Func<int, double> widths) => code => Math.Round(widths(code) / 10) * 10;

    private void AssertLikePdfium(byte[] pdf, string name)
    {
        using var ours = Render(pdf, new PdfPageRenderOptions { Dpi = Dpi });
        var reference = PdfPageRasterizer.Render(pdf, 0, Dpi);
        var actual = ToRgba(ours);
        var ssim = Ssim.Luma(actual, reference);
        var (worst, at) = WorstTile(actual, reference);
        output.WriteLine($"{name}: SSIM {ssim:F4} against PDFium, worst tile {worst:F1} pixels at {at}");
        if (ssim >= Threshold && worst <= TileLimit)
            return;
        var directory = Path.Combine(AppContext.BaseDirectory, "artifacts", "text");
        System.IO.Directory.CreateDirectory(directory);
        DiagnosticPng.Write(actual, Path.Combine(directory, name + ".ours.png"));
        DiagnosticPng.Write(reference, Path.Combine(directory, name + ".pdfium.png"));
        Assert.Fail($"{name}: SSIM {ssim:F4} against PDFium (at least {Threshold}), {worst:F1} pixels apart in the square at {at} " +
                    $"(at most {TileLimit}); both images are in {directory}.");
    }

    /// <summary>
    ///     The most luma two images differ by within one 32-pixel square, half overlapping the next, counted in whole pixels
    ///     (a pixel black in one and white in the other is 1), and where that square is.
    /// </summary>
    private static (double Pixels, (int X, int Y) At) WorstTile(RgbaImage actual, RgbaImage reference)
    {
        const int Tile = 32;
        var worst = (0.0, (0, 0));
        for (var top = 0; top + Tile <= actual.Height; top += Tile / 2)
            for (var left = 0; left + Tile <= actual.Width; left += Tile / 2)
            {
                var sum = 0.0;
                for (var y = top; y < top + Tile; y++)
                    for (var x = left; x < left + Tile; x++)
                        sum += Math.Abs(Luma(actual, x, y) - Luma(reference, x, y));
                if (sum / 255 > worst.Item1)
                    worst = (sum / 255, (left, top));
            }

        return worst;
    }

    private static double Luma(RgbaImage image, int x, int y)
    {
        var at = (y * image.Width + x) * 4;
        return 0.299 * image.Pixels[at] + 0.587 * image.Pixels[at + 1] + 0.114 * image.Pixels[at + 2];
    }

    private static RgbaImage ToRgba(PixelBuffer image)
    {
        var pixels = new byte[image.Width * image.Height * 4];
        for (var y = 0; y < image.Height; y++)
            image.Row(y).CopyTo(pixels.AsSpan(y * image.Width * 4));
        return new RgbaImage(image.Width, image.Height, pixels);
    }
}
