using System.Text;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;
using Xunit.Abstractions;
using static Pragmatic.Pdf.Tests.Rendering.PaintFiles;
using static Pragmatic.Pdf.Tests.Rendering.RenderFiles;

namespace Pragmatic.Pdf.Tests.Rendering;

/// <summary>
///     Optional content (ISO 32000-1 §8.11) in the default configuration: groups off by <c>/OFF</c> or by
///     <c>/BaseState /OFF</c>, membership dictionaries by policy and by visibility expression, marked content nested, and
///     the <c>/OC</c> entry of a form and of an image. Each page is drawn as PDFium draws it, and the stripes that must be
///     missing or present are checked by pixel.
/// </summary>
public class OptionalContentTests(ITestOutputHelper output)
{
    private const double MeanLimit = 0.5;
    private const double TileLimit = 2;

    // Five stripes, each its own colour, at x 10, 48, 86, 124 and 162, 28 wide.
    private static string Stripe(int i, string colour) => $"{colour} rg {10 + 38 * i} 10 28 80 re f ";

    [Fact]
    public void Content_in_a_group_that_is_off_is_not_drawn()
    {
        var pdf = Document("/OC /On BDC " + Stripe(0, "1 0 0") + "EMC /OC /Off BDC " + Stripe(1, "0 0.6 0") + "EMC " + Stripe(2, "0 0 1"),
            (on, off) => new PdfDictionary().Set("OFF", new PdfArray().Add(off)));

        using var image = Assert(pdf, "oc-off");
        AssertPixel(image, 24, 50, 255, 0, 0);
        AssertWhite(image, 62, 50);
        AssertPixel(image, 100, 50, 0, 0, 255);
    }

    [Fact]
    public void With_the_base_state_off_only_the_groups_named_on_are_drawn()
    {
        var pdf = Document("/OC /On BDC " + Stripe(0, "1 0 0") + "EMC /OC /Off BDC " + Stripe(1, "0 0.6 0") + "EMC",
            (on, off) => new PdfDictionary().Set("BaseState", PdfNames.Of("OFF")).Set("ON", new PdfArray().Add(on)));

        using var image = Assert(pdf, "oc-base-off");
        AssertPixel(image, 24, 50, 255, 0, 0);
        AssertWhite(image, 62, 50);
    }

    [Fact]
    public void A_membership_dictionary_is_visible_as_its_policy_says()
    {
        var pdf = Document("/OC /AnyOn BDC " + Stripe(0, "1 0 0") + "EMC /OC /AllOn BDC " + Stripe(1, "0 0.6 0") + "EMC /OC /AnyOff BDC "
                           + Stripe(2, "0 0 1") + "EMC /OC /AllOff BDC " + Stripe(3, "0.5 0.5 0") + "EMC /OC /Not BDC " + Stripe(4, "0.5 0 0.5") + "EMC",
            (on, off) => new PdfDictionary().Set("OFF", new PdfArray().Add(off)));

        using var image = Assert(pdf, "oc-membership");
        AssertPixel(image, 24, 50, 255, 0, 0);
        AssertWhite(image, 62, 50);
        AssertPixel(image, 100, 50, 0, 0, 255);
        AssertWhite(image, 138, 50);
        AssertPixel(image, 176, 50, 128, 0, 128);
    }

    [Fact]
    public void Content_nested_in_hidden_content_stays_hidden_until_the_hidden_sequence_ends()
    {
        var pdf = Document("/OC /Off BDC /Span BMC " + Stripe(0, "1 0 0") + "EMC /OC /On BDC " + Stripe(1, "0 0.6 0") + "EMC EMC "
                           + Stripe(2, "0 0 1"),
            (on, off) => new PdfDictionary().Set("OFF", new PdfArray().Add(off)));

        using var image = Assert(pdf, "oc-nested");
        AssertWhite(image, 24, 50);
        AssertWhite(image, 62, 50);
        AssertPixel(image, 100, 50, 0, 0, 255);
    }

    [Fact]
    public void A_form_or_an_image_whose_OC_entry_is_off_is_not_drawn()
    {
        var pdf = Document("/Fm0 Do /Fm1 Do q 28 0 0 80 124 10 cm /Im0 Do Q q 28 0 0 80 162 10 cm /Im1 Do Q",
            (on, off) => new PdfDictionary().Set("OFF", new PdfArray().Add(off)),
            (file, on, off, resources) =>
            {
                PdfReference Form(PdfObject group, int i) => file.WriteStream(new PdfDictionary().Set("Type", "XObject").Set("Subtype", "Form")
                    .Set("BBox", Numbers(0, 0, 200, 100)).Set("OC", group), Encoding.ASCII.GetBytes(Stripe(i, "1 0 0")));
                PdfReference Image(PdfObject group) => RenderFiles.Image(file, 1, 1, PdfNames.Of("DeviceRGB"), 8, [0, 0, 255], d => d.Set("OC", group));
                resources.Set("XObject", new PdfDictionary().Set("Fm0", Form(on, 0)).Set("Fm1", Form(off, 1)).Set("Im0", Image(on)).Set("Im1", Image(off)));
            });

        using var image = Assert(pdf, "oc-xobjects");
        AssertPixel(image, 24, 50, 255, 0, 0);
        AssertWhite(image, 62, 50);
        AssertPixel(image, 138, 50, 0, 0, 255);
        AssertWhite(image, 176, 50);
    }

    private PixelBuffer Assert(byte[] pdf, string name)
    {
        PdfiumColours.AssertLikePdfium(pdf, name, output, MeanLimit, TileLimit);
        return Render(pdf);
    }

    // Two groups, On and Off, and membership dictionaries over both, named in the page's /Properties; the configuration
    // decides which is off.
    private static byte[] Document(string content, Func<PdfIndirect, PdfIndirect, PdfDictionary> configuration,
        Action<PdfFileWriter, PdfIndirect, PdfIndirect, PdfDictionary>? more = null)
    {
        PdfIndirect? on = null, off = null;
        return Page(content, file =>
        {
            on = new PdfIndirect(file.Write(new PdfDictionary().Set("Type", PdfNames.Of("OCG")).Set("Name", new PdfString("On"u8.ToArray()))));
            off = new PdfIndirect(file.Write(new PdfDictionary().Set("Type", PdfNames.Of("OCG")).Set("Name", new PdfString("Off"u8.ToArray()))));
            PdfDictionary Membership(string policy) =>
                new PdfDictionary().Set("Type", PdfNames.Of("OCMD")).Set("OCGs", new PdfArray().Add(on).Add(off)).Set("P", PdfNames.Of(policy));
            var properties = new PdfDictionary().Set("On", on).Set("Off", off).Set("AnyOn", Membership("AnyOn")).Set("AllOn", Membership("AllOn"))
                .Set("AnyOff", Membership("AnyOff")).Set("AllOff", Membership("AllOff"))
                .Set("Not", new PdfDictionary().Set("Type", PdfNames.Of("OCMD")).Set("VE", new PdfArray().Add(PdfNames.Of("Not")).Add(off)));
            var resources = new PdfDictionary().Set("Properties", properties);
            more?.Invoke(file, on, off, resources);
            return resources;
        }, catalog: catalog => catalog.Set("OCProperties", new PdfDictionary().Set("OCGs", new PdfArray().Add(on!).Add(off!))
            .Set("D", configuration(on!, off!))));
    }
}
