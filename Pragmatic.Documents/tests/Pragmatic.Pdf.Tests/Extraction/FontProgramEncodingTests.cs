using System.Buffers.Binary;
using Pragmatic.Imaging.Codecs.Fonts;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Tests.Rendering;
using Pragmatic.Pdf.Writing;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;
using static Pragmatic.Pdf.Tests.Extraction.TextExtractionTests;

namespace Pragmatic.Pdf.Tests.Extraction;

/// <summary>
///     The text of a simple font that leaves its encoding to the embedded program and has no ToUnicode (ISO 32000-1 §9.6.6):
///     a symbolic TrueType through the glyph its cmap selects, named by its post table or its Unicode cmap, and a CFF
///     program through its built-in encoding. Liberation Sans carries a (1,0) Mac Roman subtable and a format 2 post table;
///     in Mac Roman code 0x80 is Adieresis, which StandardEncoding leaves unassigned.
/// </summary>
public class FontProgramEncodingTests
{
    [Fact]
    public void A_symbolic_truetype_without_encoding_reads_its_codes_through_the_cmap_and_post_names()
    {
        var page = Ok(Open(Embedded("TrueType", "FontFile2", TextFiles.LiberationSans, null)).ExtractPageText(1));

        Assert.Equal("AÄ", page.Text);
    }

    [Fact]
    public void A_truetype_whose_post_table_names_nothing_reads_through_its_unicode_cmap()
    {
        var page = Ok(Open(Embedded("TrueType", "FontFile2", PostVersion3(TextFiles.LiberationSans), null)).ExtractPageText(1));

        Assert.Equal("AÄ", page.Text);
    }

    [Fact]
    public void A_cff_program_without_encoding_reads_its_codes_through_its_built_in_encoding()
    {
        var cff = MinimalCff.Build((0x41, "Euro"), (0x80, "uni263A"));
        Assert.Equal("Euro", CffFont.Parse(cff).BuiltInEncoding()[0x41]); // the fixture is the CFF it means to be

        var page = Ok(Open(Embedded("Type1", "FontFile3", cff, file => file.Set("Subtype", "Type1C"))).ExtractPageText(1));

        Assert.Equal("€☺", page.Text);
    }

    // A simple font with no /Encoding and no ToUnicode, symbolic, embedding the program; the page shows codes 0x41 and 0x80.
    private static byte[] Embedded(string subtype, string fileKey, byte[] program, Action<PdfDictionary>? fileEntries) => OnePage(file =>
    {
        var stream = new PdfDictionary();
        fileEntries?.Invoke(stream);
        var descriptor = file.Write(new PdfDictionary().Set("Type", "FontDescriptor").Set("FontName", "TestFont").Set("Flags", 4)
            .Set("FontBBox", PdfArray.OfNumbers(-200, -300, 1200, 1000)).Set("ItalicAngle", 0).Set("Ascent", 900).Set("Descent", -250)
            .Set("CapHeight", 700).Set("StemV", 80).Set(fileKey, file.WriteStream(stream, program)));
        var font = file.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", subtype).Set("BaseFont", "TestFont")
            .Set("FirstChar", 0x41).Set("LastChar", 0x80).Set("Widths", PdfArray.OfNumbers([.. Enumerable.Repeat(600.0, 0x80 - 0x41 + 1)]))
            .Set("FontDescriptor", descriptor));
        return (new PdfDictionary().Set("F1", font), "BT /F1 12 Tf 72 700 Td <4180> Tj ET");
    });

    // The same font with its post table at version 3, which names no glyph.
    private static byte[] PostVersion3(byte[] font)
    {
        var copy = (byte[])font.Clone();
        Assert.True(TrueTypeFont.Parse(copy).TryGetTableRange("post", out var offset, out _));
        BinaryPrimitives.WriteUInt32BigEndian(copy.AsSpan(offset), 0x00030000);
        return copy;
    }
}
