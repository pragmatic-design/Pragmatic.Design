using System.Globalization;
using System.Text;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;
using Xunit.Abstractions;
using static Pragmatic.Pdf.Tests.Rendering.PaintFiles;
using static Pragmatic.Pdf.Tests.Rendering.RenderFiles;

namespace Pragmatic.Pdf.Tests.Rendering;

/// <summary>
///     Colours in the spaces of ISO 32000-1 §8.6 that need more than a formula, drawn as PDFium draws them: Separation and
///     DeviceN through their tint transforms, CIE L*a*b*, ICC profiles through the colour engine (PDFium converts with
///     LittleCMS), and an indexed table over a profile. Each page is a row of patches, one colour each.
/// </summary>
/// <remarks>
///     Measured on 2026-12-29: every page within a mean of 0.3 and 1.33 in its worst square, but Lab, 1.32 and 5.0, where
///     PDFium draws L*a*b* (80, -30, 50) with red 175: relative to D50 and adapted to D65 by Bradford, as an ICC conversion
///     does, the red is 164, which is what is drawn here. The limits leave room for that, not for a colour.
/// </remarks>
public class ColourSpaceTests(ITestOutputHelper output)
{
    private const double MeanLimit = 1.5;
    private const double TileLimit = 6;

    private static string Icc => Path.Combine(AppContext.BaseDirectory, "References", "Icc");

    [Fact]
    public void A_Separation_colour_draws_through_its_tint_transform()
    {
        var space = new PdfArray().Add(PdfNames.Of("Separation")).Add(PdfNames.Of("Spot")).Add(PdfNames.Of("DeviceRGB"))
            .Add(Exponential([1, 1, 1], [0.9, 0.3, 0], 2));
        AssertPatches(_ => space, [[0.2], [0.5], [0.8], [1]], "separation");
    }

    // PDFium turns DeviceCMYK into RGB its own way, and this renderer subtracts the inks from white, so the two differ on
    // any CMYK colour; what is checked here is that the tint reaches the alternate space as the transform says: the same
    // pixels as the inks painted directly.
    [Fact]
    public void A_Separation_colour_into_CMYK_paints_the_inks_its_tint_transform_gives()
    {
        var space = new PdfArray().Add(PdfNames.Of("Separation")).Add(PdfNames.Of("Spot")).Add(PdfNames.Of("DeviceCMYK"))
            .Add(Exponential([0, 0, 0, 0], [0, 0.6, 1, 0.1]));
        using var separation = Render(Page("/Cs0 cs 0.5 scn 20 20 160 60 re f", _ => new PdfDictionary().Set("ColorSpace", new PdfDictionary().Set("Cs0", space))));
        using var inks = Render(Page("0 0.3 0.5 0.05 k 20 20 160 60 re f"));

        TextFiles.AssertSameImage(inks, separation, tolerance: 1);
    }

    // L*a*b* (30, 20, -60) lies outside sRGB: relative to D50, adapted to D65 by Bradford and through the sRGB matrix, it is
    // red 0.0135, green 0.0504, blue 0.383 before the sRGB curve, (31, 63, 166) after it. PDFium draws red 0 there, so the
    // page compared with PDFium keeps its colours inside the gamut.
    [Fact]
    public void A_Lab_colour_outside_sRGB_is_converted_through_D65_and_clipped_only_where_it_must_be()
    {
        var space = new PdfArray().Add(PdfNames.Of("Lab")).Add(new PdfDictionary().Set("WhitePoint", Numbers(0.9642, 1, 0.8249))
            .Set("Range", Numbers(-100, 100, -100, 100)));
        using var image = Render(Page("/Cs0 cs 30 20 -60 scn 20 20 160 60 re f", _ => new PdfDictionary().Set("ColorSpace", new PdfDictionary().Set("Cs0", space))));

        AssertPixel(image, 100, 50, 31, 63, 166, tolerance: 2);
    }

    [Fact]
    public void A_DeviceN_colour_draws_through_a_PostScript_tint_transform()
    {
        AssertPatches(file => new PdfArray().Add(PdfNames.Of("DeviceN")).Add(Names("Cyan", "Spot")).Add(PdfNames.Of("DeviceRGB"))
            .Add(PostScript(file, "{ 2 copy add 2 div }", [0, 1, 0, 1], [0, 1, 0, 1, 0, 1])), [[0, 0], [1, 0], [0, 1], [0.3, 0.8]], "devicen");
    }

    [Fact]
    public void A_Lab_colour_draws_as_PDFium_draws_it()
    {
        var space = new PdfArray().Add(PdfNames.Of("Lab")).Add(new PdfDictionary().Set("WhitePoint", Numbers(0.9642, 1, 0.8249))
            .Set("Range", Numbers(-100, 100, -100, 100)));
        AssertPatches(_ => space, [[50, 0, 0], [60, 40, 30], [80, -30, 50], [40, 10, -30]], "lab");
    }

    [Fact]
    public void An_RGB_profile_colour_draws_through_the_colour_engine()
    {
        // Mid tones: a primary of this wide-gamut profile is clipped to the sRGB primary, which says nothing of the conversion.
        AssertPatches(file => Profile(file, "AdobeCompat-v2.icc", 3), [[0.6, 0.3, 0.2], [0.2, 0.5, 0.7], [0.4, 0.7, 0.3], [0.5, 0.5, 0.5]], "icc-rgb");
    }

    [Fact]
    public void A_grey_profile_colour_draws_through_the_colour_engine()
    {
        AssertPatches(file => Profile(file, "Grey-g18.icc", 1), [[0.2], [0.5], [0.8], [1]], "icc-grey");
    }

    [Fact]
    public void A_CMYK_profile_colour_draws_through_the_colour_engine()
    {
        AssertPatches(file => Profile(file, "Cmyk-mft2-Lab-v2.icc", 4), [[1, 0, 0, 0], [0, 1, 0, 0], [0, 0, 1, 0], [0.2, 0.3, 0.1, 0.4]], "icc-cmyk");
    }

    [Fact]
    public void An_indexed_table_over_a_profile_draws_through_the_profile()
    {
        AssertPatches(file => new PdfArray().Add(PdfNames.Of("Indexed")).Add(Profile(file, "AdobeCompat-v2.icc", 3)).Add(3)
            .Add(new PdfString(new byte[] { 153, 77, 51, 51, 128, 179, 102, 179, 77, 128, 128, 128 })), [[0], [1], [2], [3]], "indexed-icc");
    }

    [Fact]
    public void An_image_in_a_profile_space_draws_through_the_colour_engine()
    {
        var pdf = Page("q 160 0 0 80 20 10 cm /Im0 Do Q", file =>
        {
            var space = Profile(file, "AdobeCompat-v2.icc", 3);
            byte[] samples = [153, 77, 51, 51, 128, 179, 102, 179, 77, 200, 180, 60];
            return XObjects(("Im0", Image(file, 2, 2, space, 8, samples)));
        });

        PdfiumColours.AssertLikePdfium(pdf, "image-icc", output, MeanLimit, TileLimit);
    }

    [Fact]
    public void A_Separation_of_the_colorant_None_paints_nothing()
    {
        var space = new PdfArray().Add(PdfNames.Of("Separation")).Add(PdfNames.Of("None")).Add(PdfNames.Of("DeviceGray")).Add(Exponential([1], [0]));
        var pdf = Page("/Cs0 cs 1 sc 20 20 160 60 re f", _ => new PdfDictionary().Set("ColorSpace", new PdfDictionary().Set("Cs0", space)));

        using var image = Render(pdf);

        AssertWhite(image, 100, 50);
    }

    private static PdfArray Profile(PdfFileWriter file, string name, int components) =>
        new PdfArray().Add(PdfNames.Of("ICCBased")).Add(file.WriteStream(new PdfDictionary().Set("N", components), File.ReadAllBytes(Path.Combine(Icc, name))));

    // A patch 40 points wide for each colour, side by side.
    private void AssertPatches(Func<PdfFileWriter, PdfObject> space, double[][] colours, string name)
    {
        var content = new StringBuilder("/Cs0 cs ");
        for (var i = 0; i < colours.Length; i++)
        {
            foreach (var component in colours[i])
                content.Append(component.ToString(CultureInfo.InvariantCulture)).Append(' ');
            content.Append(CultureInfo.InvariantCulture, $"scn {10 + 46 * i} 20 40 60 re f ");
        }

        var pdf = Page(content.ToString(), file => new PdfDictionary().Set("ColorSpace", new PdfDictionary().Set("Cs0", space(file))));
        PdfiumColours.AssertLikePdfium(pdf, name, output, MeanLimit, TileLimit);
    }
}
