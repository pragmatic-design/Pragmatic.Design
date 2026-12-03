using Pragmatic.Imaging.Codecs.Fonts;
using Pragmatic.Testing.Visual;
using SkiaSharp;

namespace Pragmatic.Imaging.Codecs.Tests.Fonts;

/// <summary>
///     The font parser against SkiaSharp reading the same bytes: the glyph a character maps to and the advance of every
///     glyph must agree, on the fixture fonts and on the machine's own where it has them. A subset must load in Skia as a
///     font and keep the advances of the glyphs it kept. Moved with the parser from the PDF spike.
/// </summary>
public class TrueTypeFontTests
{
    public static TheoryData<string> FontNames() => FontFiles.TrueType();

    [Fact]
    public void The_font_files_are_each_listed_with_their_provenance() => ReferenceManifest.AssertComplete(FontFiles.Directory);

    [Theory]
    [MemberData(nameof(FontNames))]
    public void Maps_characters_to_the_glyphs_skia_maps_them_to(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var font = TrueTypeFont.Parse(bytes);
        using var typeface = SKTypeface.FromData(SKData.CreateCopy(bytes));

        const string sample = "The quick brown fox jumps over the lazy dog 0123456789 àèìòù ÄÖÜ €—“”";
        var expected = typeface.GetGlyphs(sample);
        var runes = sample.EnumerateRunes().ToArray();
        Assert.Equal(runes.Length, expected.Length);
        for (var i = 0; i < runes.Length; i++)
            Assert.Equal(expected[i], font.GlyphId(runes[i].Value));
    }

    [Theory]
    [MemberData(nameof(FontNames))]
    public void Reads_the_advance_width_of_every_glyph_as_skia_does(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var font = TrueTypeFont.Parse(bytes);
        using var typeface = SKTypeface.FromData(SKData.CreateCopy(bytes));
        using var skFont = new SKFont(typeface, font.UnitsPerEm); // at this size one unit is one font unit

        var glyphs = Enumerable.Range(0, font.GlyphCount).Select(g => (ushort)g).ToArray();
        var widths = skFont.GetGlyphWidths(glyphs);
        for (var g = 0; g < glyphs.Length; g++)
            Assert.Equal(widths[g], font.AdvanceWidth(glyphs[g]), 0.01);
        Assert.Equal(typeface.UnitsPerEm, font.UnitsPerEm);
    }

    [Theory]
    [MemberData(nameof(FontNames))]
    public void Reads_the_family_name_skia_reads(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var font = TrueTypeFont.Parse(bytes);
        using var typeface = SKTypeface.FromData(SKData.CreateCopy(bytes));

        Assert.Equal(typeface.FamilyName, font.FamilyName);
        Assert.Equal(typeface.IsBold, font.WeightClass >= 600);
        Assert.Equal(typeface.IsItalic, font.IsItalic);
    }

    [Fact]
    public void Kerns_a_pair_the_font_kerns_and_not_one_it_does_not()
    {
        var font = TrueTypeFont.Parse(File.ReadAllBytes(FontFiles.Regular));
        var a = font.GlyphId('A');
        var v = font.GlyphId('V');
        var o = font.GlyphId('o');

        // DejaVu Sans pulls A and V together; it leaves o after o alone.
        Assert.True(font.Kerning(a, v) < 0, $"A/V kerning is {font.Kerning(a, v)}");
        Assert.Equal(0, font.Kerning(o, o));
    }

    [Theory]
    [MemberData(nameof(FontNames))]
    public void A_subset_loads_as_a_font_with_the_glyphs_renumbered_and_their_advances_kept(string path)
    {
        var font = TrueTypeFont.Parse(File.ReadAllBytes(path));
        const string sample = "Hello, Wörld! é";
        var order = new List<ushort> { 0 };
        foreach (var rune in sample.EnumerateRunes())
        {
            var glyph = font.GlyphId(rune.Value);
            if (!order.Contains(glyph))
                order.Add(glyph);
        }

        var subset = TrueTypeSubsetter.Subset(font, order);
        var reparsed = TrueTypeFont.Parse(subset);
        using var typeface = SKTypeface.FromData(SKData.CreateCopy(subset));
        Assert.NotNull(typeface);
        using var skFont = new SKFont(typeface, font.UnitsPerEm);

        // The glyphs asked for, then the components of the composites among them (ö and é are often composites).
        Assert.True(reparsed.GlyphCount >= order.Count, $"{reparsed.GlyphCount} glyphs for {order.Count} asked");
        Assert.True(reparsed.GlyphCount < order.Count + 8, $"{reparsed.GlyphCount} glyphs for {order.Count} asked");
        var ids = Enumerable.Range(0, order.Count).Select(i => (ushort)i).ToArray();
        var widths = skFont.GetGlyphWidths(ids);
        for (var i = 1; i < order.Count; i++)
        {
            Assert.Equal(font.AdvanceWidth(order[i]), reparsed.AdvanceWidth(ids[i]));
            Assert.Equal(font.AdvanceWidth(order[i]), widths[i], 0.01);
            var original = font.GlyphData(order[i]);
            var kept = reparsed.GlyphData(ids[i]);
            Assert.Equal(original.Length, Math.Min(kept.Length, original.Length));
            // A simple glyph is byte for byte the original; a composite has its component ids rewritten.
            if (original.Length >= 2 && original[0] < 0x80)
                Assert.True(kept[..original.Length].SequenceEqual(original), "a simple glyph's outline changed");
            // Skia draws every kept glyph with an outline: composites included.
            if (original.Length > 0)
            {
                using var outline = skFont.GetGlyphPath(ids[i]);
                Assert.False(outline?.IsEmpty ?? true, $"subset glyph {i} has no outline in Skia");
            }
        }

        Assert.True(subset.Length < 20_000, $"the subset is {subset.Length} bytes of {font.Data.Length}");
    }

    [Fact]
    public void A_scan_finds_each_face_by_family_weight_and_outline_kind()
    {
        var collection = SystemFontCollection.Scan([FontFiles.Directory]);

        var regular = collection.Find("DejaVu Sans");
        Assert.NotNull(regular);
        Assert.Equal(400, regular.Weight);
        var bold = collection.Find("DejaVu Sans", 700);
        Assert.NotNull(bold);
        Assert.Equal(700, bold.Weight);
        Assert.NotEqual(regular.Path, bold.Path);
        Assert.Null(collection.Find("No Such Family"));

        // The CFF face is listed and offered: its CFF table counts as outlines the engine draws.
        var cff = Assert.Single(collection.Faces, f => f.Family == "Pragmatic CFF Test Sans");
        Assert.True(cff.HasTrueTypeOutlines);
        Assert.Same(cff, collection.Find("Pragmatic CFF Test Sans"));
    }

    [Fact]
    public void Every_truetype_font_the_machine_has_parses()
    {
        foreach (var face in SystemFontCollection.Current.Faces.Where(f => f.HasTrueTypeOutlines))
        {
            var font = TrueTypeFont.Parse(File.ReadAllBytes(face.Path));
            Assert.True(font.GlyphCount > 0, face.Path);
            Assert.True(font.HasGlyphOutlines, face.Path);
        }
    }
}
