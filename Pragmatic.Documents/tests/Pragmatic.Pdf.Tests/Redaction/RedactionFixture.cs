using System.Text;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;
using static Pragmatic.Pdf.Tests.Redaction.RedactionFiles;

namespace Pragmatic.Pdf.Tests.Redaction;

/// <summary>
///     The file the acceptance of redaction is measured on. Every secret is made of digits and everything else of letters, so
///     "nothing from inside an area is left" reads as "no digit is left", whatever reader looks.
/// </summary>
/// <remarks>
///     Page 1: digits in Helvetica (WinAnsi), in Times with a <c>/Differences</c> encoding, in a Type0 font with two-byte codes,
///     inside a kerned TJ array, inside a form XObject page 3 draws too; a JPEG and a Flate image each half under an area; a
///     text field holding digits. Page 2 is turned a quarter, with digits on it. Page 3 draws the shared form and nothing
///     else, and is not redacted: its digits stay.
/// </remarks>
internal static class RedactionFixture
{
    /// <summary>Where the images are drawn: each 100 points square, its right half under an area.</summary>
    public static readonly PdfRectangle JpegPlace = new(100, 300, 200, 400), FlatePlace = new(300, 300, 400, 400);

    /// <summary>The field holding digits, and its rectangle.</summary>
    public static readonly PdfRectangle FieldPlace = new(100, 200, 300, 220);

    public static byte[] File() => Build(writer =>
    {
        var helvetica = Font(writer);
        var times = writer.File.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", "Type1").Set("BaseFont", "Times-Roman")
            .Set("Encoding", new PdfDictionary().Set("Type", "Encoding").Set("BaseEncoding", "WinAnsiEncoding")
                .Set("Differences", new PdfArray().Add(200).Add(PdfNames.Of("five")).Add(PdfNames.Of("six")))));
        var composite = Composite(writer);
        var form = Form(writer, helvetica, "BT /F1 12 Tf 72 480 Td (SHARED 9090 FORM) Tj ET");
        var jpeg = Image(writer, 20, 20, (_, _) => (40, 160, 40), jpeg: true);
        var flate = Image(writer, 20, 20, (_, _) => (40, 40, 160), jpeg: false);
        var fonts = new PdfDictionary().Set("F1", helvetica).Set("F2", times).Set("F3", composite);
        var resources = new PdfDictionary().Set("Font", fonts)
            .Set("XObject", new PdfDictionary().Set("X1", form).Set("Im1", jpeg).Set("Im2", flate));

        var field = writer.File.Write(new PdfDictionary().Set("Type", "Annot").Set("Subtype", "Widget").Set("FT", "Tx")
            .SetText("T", "card").SetText("V", "4111111111111111").Set("F", 4)
            .Set("Rect", PdfArray.OfNumbers(FieldPlace.Left, FieldPlace.Bottom, FieldPlace.Right, FieldPlace.Top)));
        var first = new StringBuilder()
            .Append("BT /F1 12 Tf 72 700 Td (Helvetica keeps 1234 this) Tj ET\n")
            .Append("BT /F2 12 Tf 72 670 Td (Times keeps ) Tj <C8C9> Tj ( too) Tj ET\n") // codes 200 and 201 are five and six
            .Append("BT /F3 12 Tf 72 640 Td ").Append(Hex("Composite keeps 5678 also")).Append(" Tj ET\n")
            .Append("BT /F1 12 Tf 72 610 Td [(Kerned ) -120 (77) 80 (TAIL)] TJ ET\n")
            .Append("/X1 Do\n")
            .Append(Place("Im1", JpegPlace)).Append(Place("Im2", FlatePlace));
        Page(writer, resources, first.ToString(), annots: new PdfArray().Add(field));
        Page(writer, resources, "BT /F1 12 Tf 72 700 Td (Turned page 2468 here) Tj ET", rotate: 90);
        Page(writer, resources, "/X1 Do");
        writer.Catalog.Set("AcroForm", new PdfDictionary().Set("Fields", new PdfArray().Add(field)));
    });

    /// <summary>The areas: every run of digits on pages 1 and 2, the right half of each image, the field.</summary>
    public static IReadOnlyList<PdfRedactionArea> Areas(PdfDocument document)
    {
        var found = Ok(document.FindRedactions(new PdfRedactionSearch { Pattern = new System.Text.RegularExpressions.Regex(@"\d+"), Pages = [1, 2] }));
        return
        [
            .. found,
            new PdfRedactionArea(1, JpegPlace with { Left = 150 }),
            new PdfRedactionArea(1, FlatePlace with { Left = 350 }),
            new PdfRedactionArea(1, FieldPlace),
        ];
    }

    private static string Place(string name, PdfRectangle r)
        => $"q {r.Width} 0 0 {r.Height} {r.Left} {r.Bottom} cm /{name} Do Q\n";

    /// <summary>The text as the composite font's two-byte codes, each the character's own value.</summary>
    private static string Hex(string text)
    {
        var hex = new StringBuilder("<");
        foreach (var c in text)
            hex.Append(((int)c).ToString("X4", System.Globalization.CultureInfo.InvariantCulture));
        return hex.Append('>').ToString();
    }

    /// <summary>A Type0 font, Identity-H over a CIDFont with no program, every glyph 600 wide, a ToUnicode CMap for ASCII.</summary>
    private static PdfReference Composite(PdfDocumentWriter writer)
    {
        const string cmap = """
            /CIDInit /ProcSet findresource begin 12 dict begin begincmap
            /CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def
            /CMapName /Adobe-Identity-UCS def /CMapType 2 def
            1 begincodespacerange <0000> <FFFF> endcodespacerange
            1 beginbfrange <0020> <007E> <0020> endbfrange
            endcmap CMapName currentdict /CMap defineresource pop end end
            """;
        var toUnicode = writer.File.WriteStream(new PdfDictionary(), Encoding.ASCII.GetBytes(cmap));
        var descriptor = writer.File.Write(new PdfDictionary().Set("Type", "FontDescriptor").Set("FontName", "Plain").Set("Flags", 32)
            .Set("FontBBox", PdfArray.OfNumbers(0, -200, 600, 800)).Set("Ascent", 800).Set("Descent", -200).Set("CapHeight", 700)
            .Set("ItalicAngle", 0).Set("StemV", 80));
        var cid = writer.File.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", "CIDFontType2").Set("BaseFont", "Plain")
            .Set("CIDSystemInfo", new PdfDictionary().SetText("Registry", "Adobe").SetText("Ordering", "Identity").Set("Supplement", 0))
            .Set("FontDescriptor", descriptor).Set("DW", 600).Set("CIDToGIDMap", "Identity"));
        return writer.File.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", "Type0").Set("BaseFont", "Plain")
            .Set("Encoding", "Identity-H").Set("ToUnicode", toUnicode).Set("DescendantFonts", new PdfArray().Add(cid)));
    }
}
