using Pragmatic.Imaging.Codecs.Fonts;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Extraction;

/// <summary>
///     The code-to-glyph-name table a simple font's embedded program carries, for a font that leaves the encoding to it
///     (ISO 32000-1 §9.6.6): a CFF program's built-in encoding through its charset, and for a TrueType program the glyph each
///     code selects as a reader selects it (§9.6.6.4: the (3,0) subtable at the code and at 0xF000, 0xF100 and 0xF200 over
///     it, then the (1,0) subtable), named by its <c>post</c> table or, without a name there, by the code point its Unicode
///     cmap gives it.
/// </summary>
internal static class FontProgramNames
{
    /// <summary>The names, null where the program names no glyph; null when there is no program or it cannot be read.</summary>
    public static string?[]? Read(PdfDocumentReader reader, PdfDictionary? descriptor)
    {
        try
        {
            if (reader.Get<PdfStream>(descriptor, "FontFile2") is { } trueType)
                return FromTrueType(TrueTypeFont.Parse(trueType.Decode()));
            if (reader.Get<PdfStream>(descriptor, "FontFile3") is { } file3)
            {
                return reader.Get<PdfName>(file3, "Subtype")?.Value == "OpenType"
                    ? FromTrueType(TrueTypeFont.Parse(file3.Decode()))
                    : CffFont.Parse(file3.Decode()) is { IsCidKeyed: false } cff ? cff.BuiltInEncoding() : null;
            }
        }
        catch (Exception e) when (e is FontFormatException or PdfReadException or IndexOutOfRangeException or ArgumentOutOfRangeException)
        {
            return null; // a program past reading: the encoding falls back as if there were none
        }

        return null;
    }

    private static string?[]? FromTrueType(TrueTypeFont font)
    {
        if (font.IsCff)
            return font.Cff.IsCidKeyed ? null : font.Cff.BuiltInEncoding();
        var post = TrueTypeGlyphNames.Read(font);
        var names = new string?[256];
        var any = false;
        for (var code = 0; code < 256; code++)
        {
            var glyph = Glyph(font, code);
            if (glyph <= 0)
                continue;
            var name = post is not null && glyph < post.Length && post[glyph] is { } named && named != ".notdef" ? named : null;
            if (name is null && font.CodepointOf((ushort)glyph) is > 0 and <= 0x10FFFF and not (>= 0xD800 and <= 0xDFFF) and var codepoint)
                name = codepoint <= 0xFFFF ? $"uni{codepoint:X4}" : $"u{codepoint:X}";
            names[code] = name;
            any |= name is not null;
        }

        return any ? names : null;
    }

    private static int Glyph(TrueTypeFont font, int code)
    {
        foreach (var row in (ReadOnlySpan<int>)[0, 0xF000, 0xF100, 0xF200])
        {
            if (font.GlyphIdInSubtable(3, 0, row | code) is > 0 and var bySymbol)
                return bySymbol;
        }

        return font.GlyphIdInSubtable(1, 0, code);
    }
}
