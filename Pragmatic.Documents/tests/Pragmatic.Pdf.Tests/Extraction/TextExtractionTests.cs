using System.Text;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Tests.Graphics;
using Pragmatic.Pdf.Tests.Reading;
using Pragmatic.Pdf.Writing;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;

namespace Pragmatic.Pdf.Tests.Extraction;

/// <summary>
///     Text extraction against PdfPig: the library's own files line for line, other producers' files (Typst, MigraDoc, the
///     repository's invoices, PyMuPDF) with the same characters, words split where the producer left gaps, the predefined
///     encodings, Type 1 and TrueType programs read when the file gives no ToUnicode, an encrypted file, and the edits made.
/// </summary>
public class TextExtractionTests
{
    [Fact]
    public void Pages_come_back_in_order_separated_by_form_feeds()
    {
        var document = Open(Sheets(3));
        Assert.Equal("Sheet 1 of A\fSheet 2 of A\fSheet 3 of A", Ok(document.ExtractText()));
        Assert.Equal("Sheet 2 of A", Ok(document.ExtractText(2)));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.ExtractText(4));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.ExtractText(0));
    }

    [Theory]
    [InlineData("typst-1000.pdf", 1)]
    [InlineData("typst-1000.pdf", 72)]
    [InlineData("migradoc-1000.pdf", 1)]
    [InlineData("invoice-pdx-e2e.pdf", 1)]
    [InlineData("invoice-builder.pdf", 1)]
    [InlineData("payslips-batch.pdf", 1)]
    [InlineData("form-pymupdf.pdf", 1)]
    [InlineData("sample-objstm.pdf", 1)]
    [InlineData("sample-ascii.pdf", 2)]
    public void Other_producers_files_give_the_characters_pdfpig_reads(string name, int page)
    {
        var bytes = ReaderTests.Bytes(name);
        var ours = Ok(Open(bytes).ExtractText(page));
        using var pig = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.NotEmpty(Compact(ours));
        Assert.Equal(Compact(pig.GetPage(page).Text), Compact(ours)); // spacing heuristics differ: whitespace is set aside
    }

    [Fact]
    public void Words_are_separated_where_the_producer_left_gaps()
    {
        // Typst sets each word with its own positioning, MigraDoc each cell: the spaces come back from the gaps.
        // ("Unit price" wraps inside its column in both, so the header line ends at "Unit".)
        foreach (var name in new[] { "typst-1000.pdf", "migradoc-1000.pdf" })
        {
            var text = Ok(Open(ReaderTests.Bytes(name)).ExtractText(1));
            var header = text.Split('\n').First(l => l.StartsWith('#'));
            Assert.True(header.Contains("SKU Description Category Qty Unit", StringComparison.Ordinal), $"{name}: {header}");
        }
    }

    [Fact]
    public void Predefined_encodings_differences_tj_adjustments_and_line_moves_are_read()
    {
        var pdf = OnePage(file =>
        {
            var helvetica = file.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", "Type1").Set("BaseFont", "Helvetica").Set("Encoding", "WinAnsiEncoding"));
            var times = file.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", "Type1").Set("BaseFont", "Times-Roman")
                .Set("Encoding", new PdfDictionary().Set("Differences", new PdfArray().Add(65).Add(new PdfName("Omega")).Add(new PdfName("uni20AC")))));
            return (new PdfDictionary().Set("F1", helvetica).Set("F2", times),
                "BT /F1 12 Tf 72 700 Td (Caf\\351 \\223x\\224 \\200) Tj 0 -14 Td [(A) -600 (B) 20 (C)] TJ T* (next) ' /F2 12 Tf 0 -20 Td (AB) Tj ET");
        });

        var lines = Ok(Open(pdf).ExtractText()).Split('\n');
        Assert.Equal("Café “x” €", lines[0]);
        Assert.Equal("A BC", lines[1]); // -600 opens a gap, +20 closes one
        Assert.Equal("next", lines[2]); // ' with no leading set moves back to the line start: far back along it, a break
        Assert.Equal("Ω€", lines[3]);
    }

    [Fact]
    public void A_notdef_at_the_space_code_of_a_differences_array_is_still_a_space()
    {
        // pdf.js's issue4304.pdf: /Differences [32 /.notdef ...] over a standard font. MuPDF, PdfPig and pdf.js read the
        // words apart; dropping the code dropped the space and its advance with it, and the words ran together.
        var pdf = OnePage(file =>
        {
            var times = file.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", "Type1").Set("BaseFont", "Times-Roman")
                .Set("Encoding", new PdfDictionary().Set("Differences", new PdfArray().Add(32).Add(new PdfName(".notdef")).Add(39).Add(new PdfName("quotesingle")))));
            return (new PdfDictionary().Set("F1", times), "BT /F1 10 Tf 10 20 Td (two words) Tj ET");
        });

        var document = Open(pdf);
        Assert.Equal("two words", Ok(document.ExtractText()));
        var characters = Ok(document.ExtractPageText(1)).Characters;
        Assert.Equal(" ", characters[3].Text);
        Assert.Equal(2.5, characters[4].OriginX - characters[3].OriginX, 3); // Times-Roman's space, 250 units at 10 pt
    }

    [Fact]
    public void A_tounicode_named_identity_reads_each_code_as_its_utf16_unit()
    {
        // pdf.js's bug1650302_reduced.pdf: /ToUnicode /Identity-H, a name where a CMap stream belongs, over codes that are
        // UTF-16 already. MuPDF and pdf.js read it so; taken for no ToUnicode at all, the page gave no text.
        var pdf = OnePage(file =>
        {
            var cidFont = file.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", "CIDFontType2").Set("BaseFont", "DejaVuSans")
                .Set("CIDSystemInfo", new PdfDictionary().SetText("Registry", "Adobe").SetText("Ordering", "Identity").Set("Supplement", 0))
                .Set("DW", 600));
            var composite = file.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", "Type0").Set("BaseFont", "DejaVuSans")
                .Set("Encoding", "Identity-H").Set("ToUnicode", "Identity-H").Set("DescendantFonts", new PdfArray().Add(cidFont)));
            return (new PdfDictionary().Set("F1", composite), "BT /F1 12 Tf 72 700 Td <005600FD0159> Tj ET");
        });

        Assert.Equal("Výř", Ok(Open(pdf).ExtractText()));
    }

    [Fact]
    public void A_glyph_named_for_its_own_code_reads_as_that_code()
    {
        // pdf.js's french_diacritics.pdf: a bitmap Type 3 font, as TeX writes them, with no ToUnicode and glyphs named
        // a49, a224... for their codes. MuPDF reads "1 à"; names outside the glyph list gave no text. A name whose number
        // is not its code is not read: it says nothing about the character.
        var pdf = OnePage(file =>
        {
            var glyph = file.WriteStream(new PdfDictionary(), "1000 0 d0"u8.ToArray(), PdfCompression.None);
            var type3 = file.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", "Type3")
                .Set("FontMatrix", PdfArray.OfNumbers(0.001, 0, 0, 0.001, 0, 0)).Set("FontBBox", PdfArray.OfNumbers(0, 0, 1000, 1000))
                .Set("FirstChar", 49).Set("LastChar", 224).Set("Widths", PdfArray.OfNumbers([.. Enumerable.Repeat(500.0, 176)]))
                .Set("Encoding", new PdfDictionary().Set("Differences", new PdfArray()
                    .Add(49).Add(new PdfName("a49")).Add(50).Add(new PdfName("a7")).Add(224).Add(new PdfName("a224"))))
                .Set("CharProcs", new PdfDictionary().Set("a49", glyph).Set("a7", glyph).Set("a224", glyph)));
            return (new PdfDictionary().Set("F1", type3), "BT /F1 12 Tf 72 700 Td (1\\3402) Tj ET");
        });

        Assert.Equal("1à", Ok(Open(pdf).ExtractText()));
    }

    [Fact]
    public void Fonts_without_tounicode_are_read_through_their_programs()
    {
        // A symbolic Type 1 font whose encoding is in the program's clear text; a CID-keyed TrueType font with no ToUnicode,
        // its glyphs read back through the program's cmap.
        var type1 = "%!PS-AdobeFont-1.0: Test\n/FontName /Test def\n/Encoding 256 array\n0 1 255 {1 index exch /.notdef put} for\ndup 65 /Omega put\ndup 66 /eacute put\nreadonly def\ncurrentdict end\ncurrentfile eexec\n0000"u8.ToArray();
        var noto = PackagedFonts.Regular;
        var h = noto.GlyphId('H');
        var i = noto.GlyphId('i');
        Assert.True(h > 0 && i > 0);

        var pdf = OnePage(file =>
        {
            var type1File = file.WriteStream(new PdfDictionary(), type1, PdfCompression.None);
            var type1Descriptor = file.Write(new PdfDictionary().Set("Type", "FontDescriptor").Set("FontName", "Test").Set("Flags", 4).Set("FontFile", type1File));
            var symbolic = file.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", "Type1").Set("BaseFont", "Test").Set("FontDescriptor", type1Descriptor));

            var program = file.WriteStream(new PdfDictionary(), noto.Data.Span);
            var cidDescriptor = file.Write(new PdfDictionary().Set("Type", "FontDescriptor").Set("FontName", "NotoSans").Set("Flags", 32).Set("FontFile2", program));
            var cidFont = file.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", "CIDFontType2").Set("BaseFont", "NotoSans")
                .Set("CIDSystemInfo", new PdfDictionary().SetText("Registry", "Adobe").SetText("Ordering", "Identity").Set("Supplement", 0))
                .Set("FontDescriptor", cidDescriptor).Set("DW", 600).Set("CIDToGIDMap", "Identity"));
            var composite = file.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", "Type0").Set("BaseFont", "NotoSans").Set("Encoding", "Identity-H")
                .Set("DescendantFonts", new PdfArray().Add(cidFont)));
            return (new PdfDictionary().Set("F1", symbolic).Set("F2", composite),
                $"BT /F1 12 Tf 72 700 Td (AB) Tj /F2 12 Tf 0 -20 Td <{h:X4}{i:X4}> Tj ET");
        });

        Assert.Equal("Ωé\nHi", Ok(Open(pdf).ExtractText()));
    }

    [Fact]
    public void An_encrypted_file_gives_the_text_pdfpig_reads_with_the_password()
    {
        var bytes = ReaderTests.Bytes("sample-aes-256-user.pdf");
        var ours = Ok(Open(bytes, "secret").ExtractText());
        using var pig = UglyToad.PdfPig.PdfDocument.Open(bytes, new UglyToad.PdfPig.ParsingOptions { Password = "secret" });
        Assert.NotEmpty(Compact(ours));
        Assert.Equal(Compact(string.Concat(pig.GetPages().Select(p => p.Text))), Compact(ours));
    }

    [Fact]
    public void The_edits_made_are_in_the_text()
    {
        var document = Open(Sheets(3));
        document.ArrangePages([3, 1]);
        Ok(document.Stamp([new PdfStamp { Text = "Page {page}", Anchor = PdfStampAnchor.TopLeft }]));
        var pages = Ok(document.ExtractText()).Split('\f');
        Assert.Equal(2, pages.Length);
        Assert.Contains("Sheet 3 of A", pages[0], StringComparison.Ordinal);
        Assert.Contains("Page 1", pages[0], StringComparison.Ordinal);
        Assert.Contains("Sheet 1 of A", pages[1], StringComparison.Ordinal);
        Assert.Contains("Page 2", pages[1], StringComparison.Ordinal);
    }

    /// <summary>The text without whitespace: what two readers must agree on, whatever their spacing heuristics.</summary>
    internal static string Compact(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (!char.IsWhiteSpace(c))
                builder.Append(c);
        }

        return builder.ToString();
    }

    /// <summary>A US Letter page whose fonts and content <paramref name="build" /> writes, the content uncompressed.</summary>
    internal static byte[] OnePage(Func<PdfFileWriter, (PdfDictionary Fonts, string Content)> build)
    {
        using var output = new MemoryStream();
        using (var writer = new PdfDocumentWriter(output))
        {
            var (fonts, content) = build(writer.File);
            var contents = writer.File.WriteStream(new PdfDictionary(), Encoding.Latin1.GetBytes(content), PdfCompression.None);
            writer.AddPage(new PdfDictionary()
                .Set("MediaBox", PdfArray.OfNumbers(0, 0, 612, 792))
                .Set("Resources", new PdfDictionary().Set("Font", fonts))
                .Set("Contents", contents));
            writer.Finish();
        }

        return output.ToArray();
    }
}
