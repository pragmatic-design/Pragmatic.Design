using System.Text;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;
using static Pragmatic.Pdf.Tests.Rendering.PaintFiles;
using static Pragmatic.Pdf.Tests.Rendering.RenderFiles;

namespace Pragmatic.Pdf.Tests.Rendering;

/// <summary>
///     The files <see cref="ChangedFileRenderingTests" /> changes: one page each, its content stream and the forms and patterns
///     it names written unencoded, so a changed byte lands in an operator or an operand the renderer reads rather than in
///     compressed data that no longer inflates (the images and functions the helpers write stay compressed, which reaches
///     the filters). Between them they reach every part of the renderer.
/// </summary>
internal static class HostileSeeds
{
    private const PdfCompression Plain = PdfCompression.None;

    public static IReadOnlyDictionary<string, Func<byte[]>> All { get; } = new Dictionary<string, Func<byte[]>>
    {
        ["paths"] = Paths,
        ["shadings"] = Shadings,
        ["tiling"] = TilingPage,
        ["transparency"] = Transparency,
        ["text"] = Text,
        ["images"] = Images,
        ["colours"] = Colours,
        ["annotations"] = Annotations,
        ["optional"] = Optional,
    };

    private static byte[] Paths() => Page(
        "q 2 w [4 2] 1 d 1 J 1 j 1 0 0 RG 10 10 m 190 90 l 100 10 l h S Q q 20 20 160 60 re W* n 0 0 1 rg 0 0 200 100 re f Q "
        + "0.5 g 1 0 0 1 5 5 cm 0 1 0 rg 0 0 m 50 0 50 50 0 50 c f 3 M 0 j 8 w 0 0 0 RG 60 10 m 70 90 l 80 10 l S", compression: Plain);

    private static byte[] Shadings() => Page("/Sh0 sh q 0 0 100 100 re W n /Sh1 sh Q /Pattern cs /P0 scn 120 10 70 80 re f /Sh2 sh", file =>
    {
        var axial = new PdfDictionary().Set("ShadingType", 2).Set("ColorSpace", "DeviceRGB").Set("Coords", Numbers(0, 0, 200, 0))
            .Set("Function", Exponential([1, 0, 0], [0, 0, 1])).Set("Extend", Booleans(true, true));
        var radial = new PdfDictionary().Set("ShadingType", 3).Set("ColorSpace", "DeviceRGB").Set("Coords", Numbers(50, 50, 5, 60, 50, 40))
            .Set("Function", Exponential([1, 1, 0], [0, 0.5, 0])).Set("Extend", Booleans(true, false));
        var function = new PdfDictionary().Set("ShadingType", 1).Set("ColorSpace", "DeviceRGB").Set("Domain", Numbers(0, 1, 0, 1))
            .Set("Matrix", Numbers(200, 0, 0, 100, 0, 0))
            .Set("Function", PostScript(file, "{ 2 copy add 2 div }", [0, 1, 0, 1], [0, 1, 0, 1, 0, 1]));
        var pattern = new PdfDictionary().Set("PatternType", 2).Set("Shading", radial);
        return new PdfDictionary().Set("Shading", new PdfDictionary().Set("Sh0", axial).Set("Sh1", radial).Set("Sh2", function))
            .Set("Pattern", new PdfDictionary().Set("P0", pattern));
    }, compression: Plain);

    private static byte[] TilingPage() => Page("/Pattern cs /P0 scn 10 10 180 80 re f", file =>
    {
        var tile = file.WriteStream(new PdfDictionary().Set("PatternType", 1).Set("PaintType", 1).Set("TilingType", 1)
            .Set("BBox", Numbers(0, 0, 20, 20)).Set("XStep", 20).Set("YStep", 20).Set("Matrix", Numbers(0.866, 0.5, -0.5, 0.866, 3, 7))
            .Set("Resources", new PdfDictionary()), Encoding.ASCII.GetBytes("1 0 0 rg 0 0 10 10 re f 0 0 1 rg 0 15 20 3 re f"), PdfCompression.None);
        return Resource("Pattern", "P0", new PdfIndirect(tile));
    }, compression: Plain);

    private static byte[] Transparency() => Page("1 0 0 rg 0 0 200 100 re f /GS0 gs /Fm0 Do /GS1 gs 0 0 1 rg 50 20 100 60 re f", file =>
    {
        var ramp = new PdfDictionary().Set("ShadingType", 2).Set("ColorSpace", "DeviceGray").Set("Coords", Numbers(0, 0, 200, 0))
            .Set("Function", Exponential([0], [1]));
        var maskGroup = file.WriteStream(new PdfDictionary().Set("Type", "XObject").Set("Subtype", "Form").Set("BBox", Numbers(0, 0, 200, 100))
            .Set("Group", new PdfDictionary().Set("S", "Transparency").Set("CS", "DeviceGray"))
            .Set("Resources", Resource("Shading", "Sh0", ramp)), "/Sh0 sh"u8.ToArray(), PdfCompression.None);
        var group = file.WriteStream(new PdfDictionary().Set("Type", "XObject").Set("Subtype", "Form").Set("BBox", Numbers(0, 0, 200, 100))
            .Set("Group", new PdfDictionary().Set("S", "Transparency")), "0 0.6 0 rg 20 20 80 60 re f 1 1 0 rg 60 40 80 40 re f"u8.ToArray(), PdfCompression.None);
        var states = new PdfDictionary()
            .Set("GS0", new PdfDictionary().Set("BM", "Multiply").Set("ca", 0.7))
            .Set("GS1", new PdfDictionary().Set("BM", Names("Luminosity", "Normal")).Set("SMask", new PdfDictionary().Set("Type", "Mask")
                .Set("S", "Luminosity").Set("G", maskGroup).Set("TR", PostScript(file, "{ 1 exch sub }", [0, 1], [0, 1]))));
        return new PdfDictionary().Set("ExtGState", states).Set("XObject", new PdfDictionary().Set("Fm0", group));
    }, compression: Plain);

    private static byte[] Text() => Page(
        "BT /F0 24 Tf 10 60 Td 2 Tc 1 Tz (Hostile) Tj 0 -30 Td [(cl) -200 (ip)] TJ 7 Tr 100 0 Td (W) Tj ET 0 0 1 rg 0 0 200 100 re f "
        + "BT /F1 18 Tf 3 Tr 10 10 Td (invisible) Tj 0 Tr /F2 12 Tf (sym) ' ET",
        file => TextFiles.Fonts(("F0", TextFiles.Standard(file, "Helvetica-Bold")), ("F1", TextFiles.Standard(file, "Times-Italic")),
            ("F2", TextFiles.Standard(file, "Courier", null))), compression: Plain);

    private static byte[] Images()
    {
        var content = "q 40 0 0 40 10 10 cm BI /W 2 /H 2 /CS /RGB /BPC 8 ID "u8.ToArray().Concat(new byte[] { 255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 0 })
            .Concat(" EI Q q 60 0 0 60 70 20 cm /Im0 Do Q q 50 0 0 50 140 30 cm 0 0 1 rg /Im1 Do Q"u8.ToArray()).ToArray();
        return Page(content, file =>
        {
            var palette = new PdfArray().Add(PdfNames.Of("Indexed")).Add(PdfNames.Of("DeviceRGB")).Add(3)
                .Add(new PdfString(new byte[] { 255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 0 }));
            var mask = Image(file, 2, 2, PdfNames.Of("DeviceGray"), 8, [255, 128, 64, 0]);
            var indexed = Image(file, 2, 2, palette, 2, [0b0001_0000, 0b1011_0000], entries => entries.Set("SMask", mask));
            var stencil = Image(file, 8, 2, PdfNames.Of("DeviceGray"), 1, [0b1010_1010, 0b0101_0101], entries =>
            {
                entries.Remove("ColorSpace");
                entries.Set("ImageMask", PdfBoolean.True);
            });
            return XObjects(("Im0", indexed), ("Im1", stencil));
        }, compression: Plain);
    }

    private static byte[] Colours() => Page("/Sep cs 0.7 sc 10 10 40 80 re f /DN cs 0.2 0.9 sc 60 10 40 80 re f /Lab cs 60 40 -30 sc 110 10 40 80 re f "
                                            + "0.1 0.6 0.2 0.05 k 160 10 30 80 re f", file =>
    {
        var separation = new PdfArray().Add(PdfNames.Of("Separation")).Add(PdfNames.Of("Spot")).Add(PdfNames.Of("DeviceRGB"))
            .Add(Exponential([1, 1, 1], [0.8, 0.1, 0.3]));
        var deviceN = new PdfArray().Add(PdfNames.Of("DeviceN")).Add(Names("A", "B")).Add(PdfNames.Of("DeviceCMYK"))
            .Add(new PdfIndirect(PostScript(file, "{ 0 0 }", [0, 1, 0, 1], [0, 1, 0, 1, 0, 1, 0, 1])));
        var lab = new PdfArray().Add(PdfNames.Of("Lab")).Add(new PdfDictionary().Set("WhitePoint", Numbers(0.9505, 1, 1.089))
            .Set("Range", Numbers(-100, 100, -100, 100)));
        return new PdfDictionary().Set("ColorSpace", new PdfDictionary().Set("Sep", separation).Set("DN", deviceN).Set("Lab", lab));
    }, compression: Plain);

    private static byte[] Annotations()
    {
        PdfArray? annotations = null;
        return Page("0.8 g 0 0 200 15 re f", file =>
        {
            PdfIndirect Form(string content, PdfArray? matrix = null)
            {
                var form = new PdfDictionary().Set("Type", "XObject").Set("Subtype", "Form").Set("BBox", Numbers(0, 0, 10, 10));
                if (matrix is not null)
                    form.Set("Matrix", matrix);
                return new PdfIndirect(file.WriteStream(form, Encoding.ASCII.GetBytes(content), PdfCompression.None));
            }

            var states = new PdfDictionary().Set("On", Form("0 0.6 0 rg 0 0 10 10 re f")).Set("Off", Form("1 0 0 rg 0 0 10 10 re f"));
            annotations = new PdfArray()
                .Add(new PdfDictionary().Set("Subtype", "Square").Set("Rect", Numbers(20, 20, 80, 80))
                    .Set("AP", new PdfDictionary().Set("N", Form("0 0 1 rg 0 0 10 5 re f", Numbers(0, 1, -1, 0, 0, 0)))))
                .Add(new PdfDictionary().Set("Subtype", "Widget").Set("Rect", Numbers(110, 20, 170, 80)).Set("F", 4).Set("AS", "On")
                    .Set("AP", new PdfDictionary().Set("N", states)));
            return new PdfDictionary();
        }, page => page.Set("Annots", annotations!), compression: Plain);
    }

    private static byte[] Optional()
    {
        PdfIndirect? off = null;
        return Page("/OC /Off BDC 1 0 0 rg 10 10 80 80 re f EMC /OC /Vis BDC 0 0 1 rg 110 10 80 80 re f EMC", file =>
        {
            off = new PdfIndirect(file.Write(new PdfDictionary().Set("Type", "OCG").Set("Name", new PdfString("Off"u8.ToArray()))));
            var visibility = new PdfDictionary().Set("Type", "OCMD").Set("VE", new PdfArray().Add(PdfNames.Of("Not")).Add(off));
            return new PdfDictionary().Set("Properties", new PdfDictionary().Set("Off", off).Set("Vis", visibility));
        }, catalog: catalog => catalog.Set("OCProperties", new PdfDictionary().Set("OCGs", new PdfArray().Add(off!))
            .Set("D", new PdfDictionary().Set("OFF", new PdfArray().Add(off!)))), compression: Plain);
    }
}
