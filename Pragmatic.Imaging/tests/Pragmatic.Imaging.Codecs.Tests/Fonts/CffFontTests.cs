using Pragmatic.Imaging.Codecs.Fonts;
using SkiaSharp;

namespace Pragmatic.Imaging.Codecs.Tests.Fonts;

/// <summary>
///     An OpenType font with CFF outlines: parsed with its metrics, and subset into a CID-keyed CFF that parses and subsets
///     again. Moved with the parser from the PDF spike; the spike's embedding tests stay with the PDF engine.
/// </summary>
public class CffFontTests
{
    private static TrueTypeFont Font() => TrueTypeFont.Parse(File.ReadAllBytes(FontFiles.Cff));

    [Fact]
    public void A_cff_font_parses_with_its_metrics_and_glyphs()
    {
        var font = Font();
        using var typeface = SKTypeface.FromData(SKData.CreateCopy(File.ReadAllBytes(FontFiles.Cff)));

        Assert.True(font.IsCff);
        Assert.True(font.HasGlyphOutlines);
        Assert.Equal(typeface.UnitsPerEm, font.UnitsPerEm);
        Assert.Equal(typeface.GlyphCount, font.GlyphCount);
        Assert.Equal(font.GlyphCount, font.Cff.GlyphCount);
        Assert.False(font.Cff.IsCidKeyed);
        Assert.Equal(typeface.GetGlyphs("A")[0], font.GlyphId('A'));
        Assert.True(font.AdvanceWidth(font.GlyphId('A')) > 0);
    }

    [Fact]
    public void A_subset_is_a_cid_keyed_cff_that_parses_and_subsets_again()
    {
        var font = Font();
        var glyphs = new List<ushort> { 0, font.GlyphId('H'), font.GlyphId('e'), font.GlyphId('l'), font.GlyphId('o') };
        var subset = CffFont.Parse(font.Cff.Subset(glyphs));
        Assert.True(subset.IsCidKeyed);
        Assert.Equal(glyphs.Count, subset.GlyphCount);

        var again = CffFont.Parse(subset.Subset([0, 1, 2]));
        Assert.Equal(3, again.GlyphCount);
        Assert.True(again.IsCidKeyed);
    }
}
