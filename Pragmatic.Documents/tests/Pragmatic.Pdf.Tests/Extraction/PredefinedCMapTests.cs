using Pragmatic.Pdf.Extraction;
using Pragmatic.Pdf.Objects;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;
using static Pragmatic.Pdf.Tests.Extraction.TextExtractionTests;

namespace Pragmatic.Pdf.Tests.Extraction;

/// <summary>
///     The predefined CMaps of ISO 32000-1 Table 118 and the CID to Unicode tables of the Adobe character collections, as the
///     assembly ships them; and composite fonts that use them, horizontal and vertical. The expected values are read off
///     Adobe's cmap-resources: 90ms-RKSJ-H maps &lt;20&gt;–&lt;7d&gt; from CID 231 and &lt;889f&gt; to CID 1125, 90ms-RKSJ-V
///     uses it and maps &lt;8141&gt; to CID 7887, and Adobe-Japan1's cid2code.txt gives CID 264 as 0041, 1125 as 4e9c and
///     7887 as fe11 or the vertical 3001.
/// </summary>
public class PredefinedCMapTests
{
    [Fact]
    public void A_predefined_cmap_reads_codes_by_its_codespace_and_maps_them_to_cids()
    {
        var cmap = CMap.Predefined("90ms-RKSJ-H")!;

        ReadOnlySpan<byte> bytes = [0x41, 0x88, 0x9F, 0x01];
        Assert.Equal(1, cmap.NextCode(bytes, out var a));
        Assert.Equal(231 + (0x41 - 0x20), cmap.ToCid(a));
        Assert.Equal(2, cmap.NextCode(bytes[1..], out var kanji));
        Assert.Equal(1125, cmap.ToCid(kanji));
        cmap.NextCode(bytes[3..], out var control);
        Assert.Equal(0, cmap.ToCid(control)); // a code the CMap leaves unmapped is the notdef glyph
        Assert.False(cmap.Vertical);
    }

    [Fact]
    public void A_vertical_cmap_overrides_the_one_it_uses_and_inherits_the_rest()
    {
        var cmap = CMap.Predefined("90ms-RKSJ-V")!;

        Assert.True(cmap.Vertical);
        Assert.Equal(7887, cmap.ToCid(0x8141));
        Assert.Equal(1125, cmap.ToCid(0x889F));
        // Its codespace is the one it uses: one byte for ASCII, two for a lead byte.
        Assert.Equal(1, cmap.NextCode([0x41, 0x88, 0x9F, 0x41], out _));
        Assert.Equal(2, cmap.NextCode([0x88, 0x9F, 0x41, 0x41], out _));
    }

    [Fact]
    public void A_name_outside_table_118_is_not_predefined()
    {
        Assert.Null(CMap.Predefined("Hojo-H")); // deprecated, not in the standard
        Assert.Null(CMap.Predefined("../secret"));
        Assert.Same(CMap.Identity, CMap.Predefined("Identity-H"));
        Assert.True(CMap.Predefined("Identity-V")!.Vertical);
    }

    [Fact]
    public void A_collection_table_gives_the_text_of_its_cids()
    {
        var japan1 = CMapRuns.Load("Adobe-Japan1-Unicode")!;

        Assert.Equal(0x41, japan1.Find(264));
        Assert.Equal(0x4E9C, japan1.Find(1125));
        Assert.Equal(0x3001, japan1.Find(7887)); // the vertical comma reads as the comma, not its presentation form
        Assert.Equal(0x20, japan1.Find(1)); // "00a0,0020": the space, not the no-break space
        Assert.All(["GB1", "CNS1", "Korea1", "KR"], ordering => Assert.NotNull(CMapRuns.Load($"Adobe-{ordering}-Unicode")));
    }

    [Fact]
    public void A_composite_font_on_a_predefined_cmap_without_to_unicode_reads_through_its_collection()
    {
        var pdf = OnePage(file => (new PdfDictionary().Set("F1", file.Write(Japanese(file, "90ms-RKSJ-H", null))),
            "BT /F1 12 Tf 72 700 Td <41889f> Tj ET"));

        var page = Ok(Open(pdf).ExtractPageText(1));
        Assert.Equal("A亜", page.Text);
        Assert.Equal(Ok(Open(pdf).ExtractText(1)), page.Text);
        // DW 1000: each code advances one em.
        Assert.Equal(72 + 12, page.Characters[1].Box.Left, 3);
        Assert.False(page.Characters[1].Vertical);
    }

    [Fact]
    public void Vertical_writing_advances_down_the_column_by_dw2_and_centres_each_glyph()
    {
        // DW2 [880 -1000]: each glyph one em down; no W2, so the vertical origin is half the width across.
        var pdf = OnePage(file => (new PdfDictionary().Set("F1", file.Write(Japanese(file, "90ms-RKSJ-V", null))),
            "BT /F1 10 Tf 300 700 Td <889f8141889f> Tj ET"));

        var page = Ok(Open(pdf).ExtractPageText(1));
        Assert.Equal(["亜", "、", "亜"], page.Characters.Select(c => c.Text));
        Assert.All(page.Characters, c => Assert.True(c.Vertical));
        var second = page.Characters[1];
        Assert.Equal((300.0, 690.0), (second.OriginX, second.OriginY));
        Assert.Equal(new PdfRectangle(295, 680, 305, 690), second.Box);
        Assert.Equal("亜、亜", Assert.Single(page.Lines).Text);
    }

    [Fact]
    public void Vertical_writing_takes_the_metrics_of_w2_and_moves_tj_adjustments_down()
    {
        // W2: CID 1125 advances 500 down with its vertical origin 250 across and 880 up.
        var w2 = new PdfArray().Add(1125).Add(new PdfArray().Add(-500).Add(250).Add(880));
        var pdf = OnePage(file => (new PdfDictionary().Set("F1", file.Write(Japanese(file, "90ms-RKSJ-V", w2))),
            "BT /F1 10 Tf 300 700 Td [<889f> 1000 <889f>] TJ ET"));

        var page = Ok(Open(pdf).ExtractPageText(1));
        var (first, second) = (page.Characters[0], page.Characters[1]);
        Assert.Equal(new PdfRectangle(295, 695, 305, 700), first.Box);
        // 5 points of advance, then 10 more for the adjustment of 1000.
        Assert.Equal(700 - 5 - 10, second.OriginY, 6);
    }

    /// <summary>A Type0 font over a non-embedded Adobe-Japan1 CIDFont, with no ToUnicode.</summary>
    private static PdfDictionary Japanese(Pragmatic.Pdf.Writing.PdfFileWriter file, string encoding, PdfArray? w2)
    {
        var descendant = new PdfDictionary().Set("Type", "Font").Set("Subtype", "CIDFontType0").Set("BaseFont", "KozMinPr6N-Regular")
            .Set("CIDSystemInfo", new PdfDictionary().Set("Registry", PdfString.FromText("Adobe")).Set("Ordering", PdfString.FromText("Japan1")).Set("Supplement", 6))
            .Set("DW", 1000);
        if (w2 is not null)
            descendant.Set("W2", w2);
        return new PdfDictionary().Set("Type", "Font").Set("Subtype", "Type0").Set("BaseFont", "KozMinPr6N-Regular-" + encoding)
            .Set("Encoding", encoding).Set("DescendantFonts", new PdfArray().Add(file.Write(descendant)));
    }
}
