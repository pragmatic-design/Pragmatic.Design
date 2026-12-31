using System.Text;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;
using static Pragmatic.Pdf.Tests.Rendering.TextFiles;

namespace Pragmatic.Pdf.Tests.Extraction;

/// <summary>
///     Reading the fonts a document uses: each listed once on the first page that holds it, wherever the page holds it (its
///     resources, a form, an annotation's appearance, a Type 3 glyph), with its name, type, encoding and embedded program.
/// </summary>
public class FontReadingTests
{
    [Fact]
    public void Each_font_is_listed_once_with_its_program_wherever_the_page_holds_it()
    {
        var program = DejaVuSans;
        using var output = new MemoryStream();
        using (var writer = new PdfDocumentWriter(output))
        {
            var file = writer.File;
            var helvetica = file.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", "Type1").Set("BaseFont", "Helvetica").Set("Encoding", "WinAnsiEncoding"));
            var subset = Simple(file, "TrueType", "FontFile2", program, _ => 600, baseFont: "ABCDEF+DejaVuSans");
            var composite = Composite(file, "CIDFontType2", "FontFile2", program, 10, _ => 600);
            var inner = file.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", "Type1").Set("BaseFont", "Courier")
                .Set("Encoding", new PdfDictionary().Set("BaseEncoding", "MacRomanEncoding")));
            var glyph = file.WriteStream(new PdfDictionary(), Encoding.ASCII.GetBytes("0 0 d0 BT /C 1 Tf ET"));
            var type3 = file.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", "Type3").Set("Name", "Marks")
                .Set("FontBBox", PdfArray.OfNumbers(0, 0, 1, 1)).Set("FontMatrix", PdfArray.OfNumbers(1, 0, 0, 1, 0, 0))
                .Set("CharProcs", new PdfDictionary().Set("a", glyph)).Set("Encoding", new PdfDictionary().Set("Differences", new PdfArray().Add(97).Add(new PdfName("a"))))
                .Set("FirstChar", 97).Set("LastChar", 97).Set("Widths", PdfArray.OfNumbers(1))
                .Set("Resources", new PdfDictionary().Set("Font", new PdfDictionary().Set("C", inner))));
            var form = file.WriteStream(new PdfDictionary().Set("Type", "XObject").Set("Subtype", "Form").Set("BBox", PdfArray.OfNumbers(0, 0, 100, 100))
                .Set("Resources", new PdfDictionary().Set("Font", new PdfDictionary().Set("F2", subset))), Encoding.ASCII.GetBytes("BT /F2 12 Tf (A) Tj ET"));
            var appearance = file.WriteStream(new PdfDictionary().Set("Type", "XObject").Set("Subtype", "Form").Set("BBox", PdfArray.OfNumbers(0, 0, 100, 20))
                .Set("Resources", new PdfDictionary().Set("Font", new PdfDictionary().Set("F3", composite))), Encoding.ASCII.GetBytes("BT /F3 12 Tf <0001> Tj ET"));
            var annotation = file.Write(new PdfDictionary().Set("Type", "Annot").Set("Subtype", "FreeText").Set("Rect", PdfArray.OfNumbers(72, 600, 172, 620))
                .Set("AP", new PdfDictionary().Set("N", appearance)));

            writer.AddPage(new PdfDictionary().Set("MediaBox", PdfArray.OfNumbers(0, 0, 612, 792))
                .Set("Resources", new PdfDictionary().Set("Font", new PdfDictionary().Set("F1", helvetica)))
                .Set("Contents", file.WriteStream(new PdfDictionary(), Encoding.ASCII.GetBytes("BT /F1 12 Tf 72 700 Td (Hi) Tj ET"))));
            writer.AddPage(new PdfDictionary().Set("MediaBox", PdfArray.OfNumbers(0, 0, 612, 792))
                .Set("Resources", new PdfDictionary().Set("Font", new PdfDictionary().Set("F1", helvetica).Set("T3", type3))
                    .Set("XObject", new PdfDictionary().Set("Fm0", form)))
                .Set("Annots", new PdfArray().Add(annotation))
                .Set("Contents", file.WriteStream(new PdfDictionary(), Encoding.ASCII.GetBytes("/Fm0 Do BT /T3 10 Tf (a) Tj ET"))));
            writer.Finish();
        }

        var document = Open(output.ToArray());
        var fonts = Ok(document.ReadFonts());
        Assert.Equal(["Helvetica", "Marks", "Courier", "DejaVuSans", "TestFont"], fonts.Select(f => f.Name));

        var standard = fonts[0];
        Assert.Equal((1, "Type1", "WinAnsiEncoding", false, false), (standard.Page, standard.Subtype, standard.Encoding, standard.IsEmbedded, standard.IsSubset));
        Assert.Null(standard.ProgramFormat);

        var marks = fonts[1];
        Assert.Equal((2, "Type3", (string?)null), (marks.Page, marks.Subtype, marks.Encoding));
        Assert.Equal(("MacRomanEncoding", 2), (fonts[2].Encoding, fonts[2].Page)); // inside the Type 3 glyph's resources

        var embedded = fonts[3];
        Assert.Equal((2, "TrueType", true, PdfFontProgramFormat.TrueType), (embedded.Page, embedded.Subtype, embedded.IsSubset, embedded.ProgramFormat));
        Assert.Equal(program, embedded.Program!.Value.ToArray()); // the file the stream holds, byte for byte

        var cid = fonts[4];
        Assert.Equal(("Type0", "CIDFontType2", "Identity-H", PdfFontProgramFormat.TrueType), (cid.Subtype, cid.DescendantSubtype, cid.Encoding, cid.ProgramFormat));
        Assert.Equal(program, cid.Program!.Value.ToArray());

        // One page asked: its own fonts, Helvetica listed on page 2 as well.
        Assert.Equal(["Helvetica", "Marks", "Courier", "DejaVuSans", "TestFont"], Ok(document.ReadFonts(2)).Select(f => f.Name));
        Assert.Equal(["Helvetica"], Ok(document.ReadFonts(1)).Select(f => f.Name));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.ReadFonts(3));
    }
}
