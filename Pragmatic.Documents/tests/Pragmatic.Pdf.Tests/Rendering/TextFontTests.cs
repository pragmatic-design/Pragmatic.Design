using System.Buffers.Binary;
using Pragmatic.Imaging.Codecs.Fonts;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;
using static Pragmatic.Pdf.Tests.Rendering.RenderFiles;
using static Pragmatic.Pdf.Tests.Rendering.TextFiles;

namespace Pragmatic.Pdf.Tests.Rendering;

/// <summary>
///     Which outlines text is drawn with, and how: the standard 14 by name in the Liberation faces, a substitute fitted to the
///     widths the file states, a broken program replaced by a substitute, Type 3 glyph procedures, vertical writing, and the
///     render modes of ISO 32000-1 §9.3.6, the clipping ones included.
/// </summary>
public class TextFontTests
{
    private const string Words = "Hamburgefonstiv";

    [Fact]
    public void Helvetica_not_embedded_draws_as_Liberation_Sans_embedded()
    {
        var liberation = LiberationSans;
        using var named = Render(Page($"BT /F1 24 Tf 10 50 Td ({Words}) Tj ET", file => Fonts(("F1", Standard(file, "Helvetica")))));
        using var embedded = Render(Page($"BT /F1 24 Tf 10 50 Td ({Words}) Tj ET",
            file => Fonts(("F1", Simple(file, "TrueType", "FontFile2", liberation, WinAnsiWidths(liberation))))));

        Assert.True(Count(named, 0, 0, 0) > 300);
        AssertSameImage(embedded, named);
    }

    [Fact]
    public void A_substitute_is_stretched_to_the_widths_the_file_states()
    {
        var advances = WinAnsiWidths(LiberationSans);
        using var stated = Render(Page($"BT /F1 20 Tf 5 50 Td ({Words}) Tj ET",
            file => Fonts(("F1", Simple(file, "TrueType", "FontFile2", null, code => advances(code) * 1.5, baseFont: "ArialMT")))));
        using var scaled = Render(Page($"BT /F1 20 Tf 5 50 Td 150 Tz ({Words}) Tj ET", file => Fonts(("F1", Standard(file, "Helvetica")))));
        using var plain = Render(Page($"BT /F1 20 Tf 5 50 Td ({Words}) Tj ET", file => Fonts(("F1", Standard(file, "Helvetica")))));

        AssertSameImage(scaled, stated);
        Assert.True(Differing(plain, stated) > 100);
    }

    [Fact]
    public void An_embedded_program_that_does_not_parse_gives_way_to_the_substitute()
    {
        var advances = WinAnsiWidths(LiberationSans);
        var broken = new byte[64];
        Array.Fill(broken, (byte)0x5A);
        using var fallen = Render(Page($"BT /F1 24 Tf 10 50 Td ({Words}) Tj ET",
            file => Fonts(("F1", Simple(file, "TrueType", "FontFile2", broken, advances, baseFont: "Helvetica")))));
        using var named = Render(Page($"BT /F1 24 Tf 10 50 Td ({Words}) Tj ET", file => Fonts(("F1", Standard(file, "Helvetica")))));

        Assert.True(Count(named, 0, 0, 0) > 300);
        AssertSameImage(named, fallen);
    }

    [Fact]
    public void A_program_that_parses_but_breaks_when_a_glyph_is_looked_up_gives_way_to_the_substitute()
    {
        var advances = WinAnsiWidths(LiberationSans);
        // Symbolic, so its codes are looked up in the (3,0) and then the (1,0) subtable, read only then; that one is broken.
        var program = WithBrokenMacintoshSubtable(DejaVuSans);
        using var fallen = Render(Page($"BT /F1 24 Tf 10 50 Td ({Words}) Tj ET",
            file => Fonts(("F1", Simple(file, "TrueType", "FontFile2", program, advances, baseFont: "Helvetica", flags: 4)))));
        using var named = Render(Page($"BT /F1 24 Tf 10 50 Td ({Words}) Tj ET", file => Fonts(("F1", Standard(file, "Helvetica")))));

        Assert.True(Count(named, 0, 0, 0) > 300);
        AssertSameImage(named, fallen);
    }

    [Theory]
    [InlineData("Arial", 207)] // the Windows core faces leave the no-break space out of the standard order: O acute is 207
    [InlineData("CenturyGothic", 208)] // other faces keep the standard order, O acute at 208
    public void A_CIDFontType2_not_embedded_without_ToUnicode_draws_its_CIDs_in_the_order_the_named_face_numbers_its_glyphs(string baseFont, int oAcute)
    {
        // A file writing Identity-H with no program and no ToUnicode uses the face's glyph ids as its CIDs: the Latin letters
        // follow the standard Macintosh names, 'A' at 36 and 'a' at 68, each 29 below its ASCII code.
        var advances = WinAnsiWidths(LiberationSans);
        var cids = Words.Select(c => c - 29).Append(oAcute).ToArray();
        var codes = "<" + string.Concat(cids.Select(cid => cid.ToString("X4", System.Globalization.CultureInfo.InvariantCulture))) + ">";
        using var byGlyph = Render(Page($"BT /F1 24 Tf 10 50 Td {codes} Tj ET",
            file => Fonts(("F1", NotEmbeddedComposite(file, baseFont, null, cid => cid == oAcute ? advances(0xD3) : cid is >= 3 and <= 97 ? advances(cid + 29) : 0)))));
        using var named = Render(Page($"BT /F1 24 Tf 10 50 Td ({Words}\\323) Tj ET", file => Fonts(("F1", Standard(file, "Helvetica")))));

        Assert.True(Count(named, 0, 0, 0) > 300);
        AssertSameImage(named, byGlyph);
    }

    [Fact]
    public void A_ToUnicode_named_Identity_H_makes_each_code_of_a_font_not_embedded_its_character()
    {
        var advances = WinAnsiWidths(LiberationSans);
        var codes = "<" + string.Concat((Words + "Ó").Select(c => ((int)c).ToString("X4", System.Globalization.CultureInfo.InvariantCulture))) + ">";
        using var byCharacter = Render(Page($"BT /F1 24 Tf 10 50 Td {codes} Tj ET",
            file => Fonts(("F1", NotEmbeddedComposite(file, "TestFont", "Identity-H", cid => cid == 0xD3 ? advances(0xD3) : cid is >= 32 and <= 126 ? advances(cid) : 0)))));
        using var named = Render(Page($"BT /F1 24 Tf 10 50 Td ({Words}\\323) Tj ET", file => Fonts(("F1", Standard(file, "Helvetica")))));

        Assert.True(Count(named, 0, 0, 0) > 300);
        AssertSameImage(named, byCharacter);
    }

    [Fact]
    public void Symbol_not_embedded_draws_nothing_but_still_advances()
    {
        using var image = Render(Page("BT /F1 20 Tf 10 50 Td (abc) Tj /F2 20 Tf (X) Tj ET",
            file => Fonts(("F1", Standard(file, "Symbol", null)), ("F2", Standard(file, "Helvetica")))));
        using var alone = Render(Page("BT /F2 20 Tf 10 50 Td (X) Tj ET", file => Fonts(("F2", Standard(file, "Helvetica")))));

        var ink = Ink(image)!.Value;
        Assert.True(ink.Left > Ink(alone)!.Value.Left + 20, "The Symbol codes did not advance the X past where it would start alone.");
    }

    [Fact]
    public void Type3_glyphs_are_their_procedures_scaled_by_the_font_matrix_in_the_fill_colour()
    {
        using var image = Render(Page("BT 1 0 0 rg /T3 20 Tf 10 10 Td (aab) Tj ET", file => Fonts(("T3", Type3(file)))));

        AssertPixel(image, 20, 80, 255, 0, 0); // the first square, 20 points wide from x 10
        AssertPixel(image, 40, 80, 255, 0, 0); // the second, one advance of 1000 units at 20 points along
        AssertWhite(image, 20, 65);
        AssertPixel(image, 55, 85, 255, 0, 0); // the b, a half-size square advancing 500 units
        AssertWhite(image, 55, 75);
        AssertWhite(image, 65, 85);
    }

    [Fact]
    public void Type3_glyphs_are_not_drawn_in_the_invisible_mode()
    {
        using var image = Render(Page("BT 3 Tr 1 0 0 rg /T3 20 Tf 10 10 Td (aa) Tj ET", file => Fonts(("T3", Type3(file)))));
        Assert.Null(Ink(image));
    }

    [Fact]
    public void Identity_V_stacks_the_glyphs_downward()
    {
        var font = DejaVuSans;
        var codes = GlyphHex(font, "HHH");
        using var vertical = Render(Page($"BT /F1 20 Tf 100 90 Td {codes} Tj ET",
            file => Fonts(("F1", Composite(file, "CIDFontType2", "FontFile2", font, 6000, GlyphWidths(font), encoding: "Identity-V")))));

        var (left, top, right, bottom) = Ink(vertical)!.Value;
        Assert.InRange(bottom - top, 50, 62); // three glyphs a 1000-unit advance apart, the last one cap-high
        Assert.InRange(right - left, 10, 16); // one H wide
        Assert.InRange((left + right) / 2.0, 95, 105); // centred on the origin, by the default vertical origin
        Assert.True(top > 10, "The column starts below the origin, the first glyph's top 880 units under it.");
    }

    [Fact]
    public void Stroke_and_fill_modes_paint_in_the_colours_they_name()
    {
        using var fill = Render(ModePage(0));
        using var stroke = Render(ModePage(1));
        using var both = Render(ModePage(2));
        using var invisible = Render(ModePage(3));

        Assert.True(Count(fill, 255, 0, 0) > 300 && Count(fill, 0, 0, 255) == 0);
        Assert.True(Count(stroke, 0, 0, 255) > 300 && Count(stroke, 255, 0, 0) == 0);
        Assert.True(Count(both, 0, 0, 255) > 300 && Count(both, 255, 0, 0) > 50);
        Assert.Null(Ink(invisible));
    }

    [Fact]
    public void The_clip_mode_adds_the_glyphs_to_the_clip_from_ET_until_the_state_is_restored()
    {
        using var clipped = Render(Page("q BT 7 Tr /F1 40 Tf 10 30 Td (Hamb) Tj ET 0 0 1 rg 0 0 200 100 re f Q 0 g 190 0 10 10 re f",
            file => Fonts(("F1", Standard(file, "Helvetica")))));
        using var filled = Render(Page("BT 0 0 1 rg /F1 40 Tf 10 30 Td (Hamb) Tj ET 0 g 190 0 10 10 re f",
            file => Fonts(("F1", Standard(file, "Helvetica")))));

        Assert.True(Count(filled, 0, 0, 255) > 300);
        AssertSameImage(filled, clipped, tolerance: 3);
    }

    [Fact]
    public void Fill_and_clip_fills_the_glyphs_and_then_clips_to_them()
    {
        using var image = Render(Page("q BT 4 Tr 1 0 0 rg /F1 40 Tf 10 30 Td (Hamb) Tj ET 0 0 1 rg 0 0 100 100 re f Q",
            file => Fonts(("F1", Standard(file, "Helvetica")))));
        using var filled = Render(Page("BT 1 0 0 rg /F1 40 Tf 10 30 Td (Hamb) Tj ET", file => Fonts(("F1", Standard(file, "Helvetica")))));

        Assert.True(Count(image, 0, 0, 255) > 100, "The left half of the glyphs is painted blue through the clip.");
        Assert.True(Count(image, 255, 0, 0) > 100, "The right half keeps the red fill.");
        for (var y = 0; y < filled.Height; y++)
            for (var x = 0; x < filled.Width; x++)
                if (filled.Row(y).Slice(x * 4, 3).IndexOfAnyExcept((byte)255) < 0)
                    AssertWhite(image, x, y); // nothing painted where the glyphs did not reach
    }

    /// <summary>
    ///     The TrueType font with its (1,0) cmap subtable, format 6 in DejaVu Sans, relabelled format 4 with 32767 segments:
    ///     its arrays run past the table. The font parses, since only the Unicode subtables are read then, and breaks when a
    ///     code is first looked up in that one.
    /// </summary>
    private static byte[] WithBrokenMacintoshSubtable(byte[] font)
    {
        var data = (byte[])font.Clone();
        Assert.True(TrueTypeFont.Parse(data).TryGetTableRange("cmap", out var cmap, out _));
        var count = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(cmap + 2));
        for (var i = 0; i < count; i++)
        {
            var record = cmap + 4 + i * 8;
            if (BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(record)) != 1 || BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(record + 2)) != 0)
                continue;
            var subtable = cmap + (int)BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(record + 4));
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(subtable), 4);
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(subtable + 6), 0xFFFE);
            return data;
        }

        Assert.Fail("No (1,0) cmap subtable.");
        return data;
    }

    /// <summary>
    ///     A Type 0 font in Identity-H over a CIDFontType2 in the Identity ordering with no program, and a ToUnicode entry only
    ///     when <paramref name="toUnicodeName" /> names one.
    /// </summary>
    private static PdfReference NotEmbeddedComposite(PdfFileWriter file, string baseFont, string? toUnicodeName, Func<int, double> widthOf)
    {
        var descriptor = file.Write(new PdfDictionary().Set("Type", "FontDescriptor").Set("FontName", baseFont).Set("Flags", 32)
            .Set("FontBBox", PdfArray.OfNumbers(-200, -300, 1200, 1000)).Set("ItalicAngle", 0).Set("Ascent", 900).Set("Descent", -250)
            .Set("CapHeight", 700).Set("StemV", 80));
        var widths = new double[258];
        for (var cid = 0; cid < widths.Length; cid++)
            widths[cid] = widthOf(cid);
        var cidFont = new PdfDictionary().Set("Type", "Font").Set("Subtype", "CIDFontType2").Set("BaseFont", baseFont)
            .Set("CIDSystemInfo", new PdfDictionary().SetText("Registry", "Adobe").SetText("Ordering", "Identity").Set("Supplement", 0))
            .Set("FontDescriptor", descriptor).Set("W", new PdfArray().Add(0).Add(PdfArray.OfNumbers(widths)));
        var font = new PdfDictionary().Set("Type", "Font").Set("Subtype", "Type0").Set("BaseFont", baseFont).Set("Encoding", "Identity-H")
            .Set("DescendantFonts", new PdfArray().Add(file.Write(cidFont)));
        if (toUnicodeName is not null)
            font.Set("ToUnicode", toUnicodeName);
        return file.Write(font);
    }

    private static byte[] ModePage(int mode) =>
        Page($"BT {mode} Tr 1 0 0 rg 0 0 1 RG 1.5 w /F1 40 Tf 10 30 Td (Hamb) Tj ET", file => Fonts(("F1", Standard(file, "Helvetica"))));

    /// <summary>A Type 3 font whose <c>a</c> is a full-em square and <c>b</c> a half-em square, both in the current colour (d0).</summary>
    private static PdfReference Type3(PdfFileWriter file)
    {
        var square = file.WriteStream(new PdfDictionary(), "1000 0 d0 0 0 1000 1000 re f"u8);
        var half = file.WriteStream(new PdfDictionary(), "500 0 d0 0 0 500 500 re f"u8);
        return file.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", "Type3")
            .Set("FontBBox", PdfArray.OfNumbers(0, 0, 1000, 1000)).Set("FontMatrix", PdfArray.OfNumbers(0.001, 0, 0, 0.001, 0, 0))
            .Set("CharProcs", new PdfDictionary().Set("square", square).Set("half", half))
            .Set("Encoding", new PdfDictionary().Set("Differences", new PdfArray().Add(97).Add(PdfNames.Of("square")).Add(PdfNames.Of("half"))))
            .Set("FirstChar", 97).Set("LastChar", 98).Set("Widths", PdfArray.OfNumbers(1000, 500)).Set("Resources", new PdfDictionary()));
    }
}
