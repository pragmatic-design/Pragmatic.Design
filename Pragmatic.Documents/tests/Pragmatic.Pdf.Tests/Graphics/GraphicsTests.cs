using Pragmatic.Imaging.Codecs.Fonts;
using Pragmatic.Pdf.Graphics;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;
using UglyToad.PdfPig;

namespace Pragmatic.Pdf.Tests.Graphics;

/// <summary>
///     Text written through an embedded subset font comes back out of an independent reader as the same
///     string, at the positions the font's advances and kerning give, in a font named after the original.
/// </summary>
public class GraphicsTests
{
    private static TrueTypeFont Regular => PackagedFonts.Regular;

    private static TrueTypeFont Bold => PackagedFonts.Bold;

    [Fact]
    public void Text_shown_by_glyph_id_is_extracted_as_the_characters_it_stood_for()
    {
        var font = Regular;
        const string line1 = "Hello, Wörld!";
        const string line2 = "AVAVAV";
        var bytes = WriteOnePage(font, [(line1, 72, 700, 12, true), (line2, 72, 650, 24, true)]);

        using var document = UglyToad.PdfPig.PdfDocument.Open(bytes);
        var page = document.GetPage(1);
        Assert.Equal(line1 + line2, page.Text); // PdfPig joins the lines without a separator

        var letters = page.Letters;
        Assert.Equal(line1.Length - 1 + line2.Length, letters.Count(l => !string.IsNullOrWhiteSpace(l.Value))); // the space has no letter
        var h = letters[0];
        Assert.Equal("H", h.Value);
        Assert.Equal(72, h.StartBaseLine.X, 2);
        Assert.Equal(700, h.StartBaseLine.Y, 2);
        Assert.Equal(12, h.PointSize, 2);
        Assert.Contains("NotoSans-Regular", h.FontName ?? "", StringComparison.Ordinal);

        // The second glyph starts one advance after the first.
        var e = letters[1];
        Assert.Equal(72 + font.AdvanceWidth(font.GlyphId('H')) * 12.0 / font.UnitsPerEm, e.StartBaseLine.X, 2);
    }

    [Fact]
    public void Kerning_pulls_the_pair_together_by_the_font_s_amount()
    {
        var font = Regular;
        var kerned = WriteOnePage(font, [("AV", 72, 700, 24, true)]);
        var plain = WriteOnePage(font, [("AV", 72, 700, 24, false)]);

        using var kernedDocument = UglyToad.PdfPig.PdfDocument.Open(kerned);
        using var plainDocument = UglyToad.PdfPig.PdfDocument.Open(plain);
        var kernedV = kernedDocument.GetPage(1).Letters[1].StartBaseLine.X;
        var plainV = plainDocument.GetPage(1).Letters[1].StartBaseLine.X;

        var expected = font.Kerning(font.GlyphId('A'), font.GlyphId('V')) * 24.0 / font.UnitsPerEm;
        Assert.True(expected < 0);
        Assert.Equal(expected, kernedV - plainV, 2);
    }

    [Fact]
    public void Two_fonts_on_one_page_are_two_resources()
    {
        var regular = Regular;
        var bold = Bold;

        using var output = new MemoryStream();
        using (var writer = new PdfDocumentWriter(output))
        {
            var f1 = new EmbeddedFont(regular, "F1", writer.File.Allocate());
            var f2 = new EmbeddedFont(bold, "F2", writer.File.Allocate());
            using var content = new ContentStreamBuilder();
            content.BeginText();
            Show(content, f1, "Sans", 72, 700, 12, false);
            Show(content, f2, "Serif", 72, 680, 12, false);
            content.EndText();
            var stream = writer.File.WriteStream(new PdfDictionary(), content.Written);
            writer.AddPage(new PdfDictionary()
                .Set("MediaBox", PdfArray.OfNumbers(0, 0, 595.276, 841.89))
                .Set("Contents", stream)
                .Set("Resources", new PdfDictionary().Set("Font", new PdfDictionary().Set("F1", f1.Reference).Set("F2", f2.Reference))));
            f1.Write(writer.File);
            f2.Write(writer.File);
            writer.Finish();
        }

        using var document = UglyToad.PdfPig.PdfDocument.Open(output.ToArray());
        var page = document.GetPage(1);
        Assert.Equal("SansSerif", page.Text);
        var fonts = page.Letters.Select(l => l.FontName ?? "").Distinct().ToList();
        Assert.Equal(2, fonts.Count);
        Assert.Contains(fonts, f => f.Contains("NotoSans-Regular", StringComparison.Ordinal));
        Assert.Contains(fonts, f => f.Contains("NotoSans-Bold", StringComparison.Ordinal));
    }

    private static byte[] WriteOnePage(TrueTypeFont font, (string Text, double X, double Y, double Size, bool Kern)[] lines)
    {
        using var output = new MemoryStream();
        using (var writer = new PdfDocumentWriter(output))
        {
            var embedded = new EmbeddedFont(font, "F1", writer.File.Allocate());
            using var content = new ContentStreamBuilder();
            content.BeginText();
            foreach (var (text, x, y, size, kern) in lines)
                Show(content, embedded, text, x, y, size, kern);
            content.EndText();
            var stream = writer.File.WriteStream(new PdfDictionary(), content.Written);
            writer.AddPage(new PdfDictionary()
                .Set("MediaBox", PdfArray.OfNumbers(0, 0, 595.276, 841.89))
                .Set("Contents", stream)
                .Set("Resources", new PdfDictionary().Set("Font", new PdfDictionary().Set("F1", embedded.Reference))));
            embedded.Write(writer.File);
            writer.Finish();
        }

        return output.ToArray();
    }

    private static void Show(ContentStreamBuilder content, EmbeddedFont font, string text, double x, double y, double size, bool kern)
    {
        var runes = text.EnumerateRunes().ToArray();
        var glyphs = new ushort[runes.Length]; // subset ids
        var adjustments = new int[runes.Length];
        for (var i = 0; i < runes.Length; i++)
        {
            var original = font.Font.GlyphId(runes[i].Value);
            glyphs[i] = font.Use(original, runes[i].Value);
            if (kern && i + 1 < runes.Length)
            {
                var next = font.Font.GlyphId(runes[i + 1].Value);
                // TJ adjustments are in thousandths of the text space unit, positive to the left.
                adjustments[i] = -(int)Math.Round(font.Font.Kerning(original, next) * 1000.0 / font.Font.UnitsPerEm);
            }
        }

        content.SetFont(font.ResourceName, size);
        content.SetTextPosition(x, y);
        if (kern)
            content.ShowGlyphs(glyphs, adjustments);
        else
            content.ShowGlyphs(glyphs);
    }
}
