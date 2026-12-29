using System.Text;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;
using Xunit.Abstractions;
using static Pragmatic.Pdf.Tests.Rendering.PaintFiles;
using static Pragmatic.Pdf.Tests.Rendering.RenderFiles;

namespace Pragmatic.Pdf.Tests.Rendering;

/// <summary>
///     The transparency model of ISO 32000-1 §11, drawn as PDFium draws it: each blend mode over a backdrop of colours, soft
///     masks made from luminosity and from alpha, a transfer function on a mask, and a group put on the page as a whole.
/// </summary>
/// <remarks>
///     Measured on 2026-12-29: at worst a mean of 0.42 and 2.0 in a square (Luminosity, a rounding of the luminosity of red);
///     the limits leave room for rounding, not for a colour.
/// </remarks>
public class TransparencyTests(ITestOutputHelper output)
{
    private const double MeanLimit = 1;
    private const double TileLimit = 3;

    // Four stripes of backdrop, the left quarter of the page left white, and a band across them in the blend mode.
    private const string Backdrop = "1 0 0 rg 50 0 38 100 re f 0 0.6 0.2 rg 88 0 37 100 re f 0.1 0.2 0.9 rg 125 0 38 100 re f "
                                    + "0.5 0.5 0.5 rg 163 0 37 100 re f ";

    [Theory]
    [InlineData("Multiply")]
    [InlineData("Screen")]
    [InlineData("Overlay")]
    [InlineData("Darken")]
    [InlineData("Lighten")]
    [InlineData("ColorDodge")]
    [InlineData("ColorBurn")]
    [InlineData("HardLight")]
    [InlineData("SoftLight")]
    [InlineData("Difference")]
    [InlineData("Exclusion")]
    [InlineData("Hue")]
    [InlineData("Saturation")]
    [InlineData("Color")]
    [InlineData("Luminosity")]
    public void A_blend_mode_mixes_a_colour_with_the_backdrop_as_PDFium_does(string mode)
    {
        var pdf = Page(Backdrop + "/GS0 gs 0.8 0.4 0.2 rg 10 20 180 25 re f 0.3 0.7 0.9 rg 10 55 180 25 re f",
            _ => new PdfDictionary().Set("ExtGState", new PdfDictionary().Set("GS0", new PdfDictionary().Set("BM", PdfNames.Of(mode)))));

        PdfiumColours.AssertLikePdfium(pdf, "blend-" + mode, output, MeanLimit, TileLimit);
    }

    [Fact]
    public void A_blend_mode_with_a_constant_alpha_mixes_part_of_the_colour()
    {
        var pdf = Page(Backdrop + "/GS0 gs 0.8 0.4 0.2 rg 10 20 180 60 re f",
            _ => new PdfDictionary().Set("ExtGState", new PdfDictionary().Set("GS0", new PdfDictionary().Set("BM", PdfNames.Of("Multiply")).Set("ca", 0.6))));

        PdfiumColours.AssertLikePdfium(pdf, "blend-alpha", output, MeanLimit, TileLimit);
    }

    [Fact]
    public void A_luminosity_soft_mask_shows_a_fill_as_much_as_the_group_is_light()
    {
        var pdf = Page("/GS0 gs 1 0 0 rg 0 0 200 100 re f", file => Masked(file, "Luminosity", "/Sh0 sh", null));

        PdfiumColours.AssertLikePdfium(pdf, "mask-luminosity", output, MeanLimit, TileLimit);
    }

    [Fact]
    public void A_transfer_function_maps_each_value_of_a_soft_mask()
    {
        var pdf = Page("/GS0 gs 1 0 0 rg 0 0 200 100 re f", file => Masked(file, "Luminosity", "/Sh0 sh", Exponential([1], [0])));

        PdfiumColours.AssertLikePdfium(pdf, "mask-transfer", output, MeanLimit, TileLimit);
    }

    [Fact]
    public void An_alpha_soft_mask_shows_a_fill_as_much_as_the_group_is_opaque()
    {
        var pdf = Page("0 0 1 rg 0 40 200 20 re f /GS0 gs 1 0 0 rg 0 0 200 100 re f",
            file => Masked(file, "Alpha", "0 0 0 rg 20 10 70 80 re f /GS1 gs 110 10 70 80 re f", null));

        PdfiumColours.AssertLikePdfium(pdf, "mask-alpha", output, MeanLimit, TileLimit);
    }

    [Fact]
    public void A_transparency_group_with_a_constant_alpha_is_put_on_the_page_as_a_whole()
    {
        var pdf = Page("0 0 1 rg 0 40 200 20 re f /GS0 gs /Fm0 Do", file =>
        {
            var form = file.WriteStream(new PdfDictionary().Set("Type", "XObject").Set("Subtype", "Form").Set("BBox", Numbers(0, 0, 200, 100))
                    .Set("Group", new PdfDictionary().Set("S", PdfNames.Of("Transparency"))),
                Encoding.ASCII.GetBytes("1 0 0 rg 20 10 100 80 re f 0 0.6 0 rg 80 10 100 80 re f"));
            return XObjects(("Fm0", form)).Set("ExtGState", new PdfDictionary().Set("GS0", new PdfDictionary().Set("ca", 0.5)));
        });

        PdfiumColours.AssertLikePdfium(pdf, "group-alpha", output, MeanLimit, TileLimit);
    }

    [Fact]
    public void A_soft_mask_of_None_shows_everything_again()
    {
        var pdf = Page("/GS0 gs /GS2 gs 1 0 0 rg 0 0 200 100 re f", file =>
        {
            var resources = Masked(file, "Luminosity", "/Sh0 sh", null);
            ((PdfDictionary)resources["ExtGState"]!).Set("GS2", new PdfDictionary().Set("SMask", PdfNames.Of("None")));
            return resources;
        });

        using var image = Render(pdf);

        AssertPixel(image, 10, 50, 255, 0, 0);
        AssertPixel(image, 190, 50, 255, 0, 0);
    }

    // GS0 sets a soft mask made from a group drawing <paramref name="content" />; Sh0 is a ramp from black at the left to
    // white at the right, and GS1 half alpha, for the group to use.
    private static PdfDictionary Masked(PdfFileWriter file, string kind, string content, PdfObject? transfer)
    {
        var ramp = new PdfDictionary().Set("ShadingType", 2).Set("ColorSpace", PdfNames.Of("DeviceGray")).Set("Coords", Numbers(0, 0, 200, 0))
            .Set("Function", Exponential([0], [1]));
        var groupResources = new PdfDictionary().Set("Shading", new PdfDictionary().Set("Sh0", ramp))
            .Set("ExtGState", new PdfDictionary().Set("GS1", new PdfDictionary().Set("ca", 0.5)));
        var group = file.WriteStream(new PdfDictionary().Set("Type", "XObject").Set("Subtype", "Form").Set("BBox", Numbers(0, 0, 200, 100))
            .Set("Group", new PdfDictionary().Set("S", PdfNames.Of("Transparency")).Set("CS", PdfNames.Of("DeviceGray")))
            .Set("Resources", groupResources), Encoding.ASCII.GetBytes(content));
        var mask = new PdfDictionary().Set("Type", PdfNames.Of("Mask")).Set("S", PdfNames.Of(kind)).Set("G", group);
        if (transfer is not null)
            mask.Set("TR", transfer);
        return new PdfDictionary().Set("ExtGState", new PdfDictionary().Set("GS0", new PdfDictionary().Set("SMask", mask)));
    }
}
