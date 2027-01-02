using System.Buffers.Binary;
using Pragmatic.Imaging.Codecs.Fonts;

namespace Pragmatic.Imaging.Codecs.Tests.Fonts;

/// <summary>
///     One cmap subtable read by its platform and encoding, as a PDF renderer looks a simple TrueType font's codes up
///     (ISO 32000-1 §9.6.6.4): DejaVu Sans has (0,3), (0,10), (1,0) in format 6, (3,1) and (3,10).
/// </summary>
public class CmapSubtableTests
{
    [Fact]
    public void The_Macintosh_Roman_subtable_maps_a_code_to_the_glyph_of_its_character()
    {
        var font = TrueTypeFont.Parse(File.ReadAllBytes(FontFiles.Regular));

        Assert.True(font.HasUnicodeCmap);
        Assert.Equal(font.GlyphId('A'), font.GlyphIdInSubtable(1, 0, 'A'));
        Assert.Equal(font.GlyphId('A'), font.GlyphIdInSubtable(3, 1, 'A'));
    }

    [Fact]
    public void A_subtable_the_font_does_not_have_is_minus_one_and_an_unmapped_code_zero()
    {
        var font = TrueTypeFont.Parse(File.ReadAllBytes(FontFiles.Regular));

        Assert.Equal(-1, font.GlyphIdInSubtable(3, 0, 'A'));
        Assert.Equal(0, font.GlyphIdInSubtable(3, 1, 0xE000));
    }

    [Theory]
    [InlineData(0xFFFFFFF0u)] // negative as an int
    [InlineData(0xFFFFFFFEu)] // wraps round to a small number when the subtable's header length is added to it
    public void A_record_whose_offset_is_past_two_gigabytes_names_no_subtable(uint offset)
    {
        var data = File.ReadAllBytes(FontFiles.Regular);
        var record = RecordOf(data, 1, 0);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(record + 4), offset);

        var font = TrueTypeFont.Parse(data);

        Assert.Equal(-1, font.GlyphIdInSubtable(1, 0, 'A'));
    }

    [Fact]
    public void A_font_whose_only_unicode_subtable_is_in_format_zero_maps_its_characters()
    {
        var data = File.ReadAllBytes(FontFiles.Regular);
        var glyph = TrueTypeFont.Parse(data).GlyphId('A');
        Assert.InRange(glyph, 1, 255);
        Assert.True(TrueTypeFont.Parse(data).TryGetTableRange("cmap", out var cmap, out var length));
        Assert.True(length >= 12 + 262);

        // The table rewritten in place: one record, (0, 0), and its byte-per-code subtable mapping 'A' alone.
        var table = data.AsSpan(cmap, length);
        table.Clear();
        BinaryPrimitives.WriteUInt16BigEndian(table[2..], 1);
        BinaryPrimitives.WriteUInt32BigEndian(table[8..], 12);
        BinaryPrimitives.WriteUInt16BigEndian(table[14..], 262);
        table[12 + 6 + 'A'] = (byte)glyph;

        var font = TrueTypeFont.Parse(data);

        Assert.True(font.HasUnicodeCmap);
        Assert.Equal(glyph, font.GlyphId('A'));
        Assert.Equal(0, font.GlyphId('B'));
    }

    /// <summary>The position in the file of the cmap encoding record of (<paramref name="platform" />, <paramref name="encoding" />).</summary>
    private static int RecordOf(byte[] data, int platform, int encoding)
    {
        Assert.True(TrueTypeFont.Parse(data).TryGetTableRange("cmap", out var cmap, out _));
        var count = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(cmap + 2));
        for (var i = 0; i < count; i++)
        {
            var record = cmap + 4 + i * 8;
            if (BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(record)) == platform && BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(record + 2)) == encoding)
                return record;
        }

        Assert.Fail($"No cmap record ({platform}, {encoding}).");
        return -1;
    }
}
