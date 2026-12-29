using Pragmatic.Imaging.Codecs.Fonts;
using Pragmatic.Pdf.Extraction;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Rendering.Fonts;

// Simple fonts (§9.6): a glyph and a width for each of the 256 codes, by the rules of the program's format.
internal static partial class RenderFontLoader
{
    private const int SymbolicFlag = 4;
    private const int NonsymbolicFlag = 32;

    // What the extraction assumes for a font that states no widths and has no program to read them from.
    private const float AssumedWidth = 0.5f;

    private static SimpleFont LoadSimple(PdfDocumentReader reader, PdfDictionary font, bool embedded)
    {
        var descriptor = reader.Get<PdfDictionary>(font, "FontDescriptor");
        var flags = (int)Number(reader, descriptor, "Flags", 0);
        var symbolic = (flags & SymbolicFlag) != 0 && (flags & NonsymbolicFlag) == 0;
        var program = Program(reader, descriptor, embedded);
        var baseFont = reader.Get<PdfName>(font, "BaseFont")?.Value;

        TrueTypeFont? substitute = null;
        if (program is null)
        {
            substitute = SubstituteFonts.For(baseFont, flags, Number(reader, descriptor, "FontWeight", 400), Number(reader, descriptor, "ItalicAngle", 0));
            if (substitute is not null)
                program = new TrueTypeProgram(substitute);
        }

        var names = EncodingNames(reader, font, InitialNames(program, substitute, symbolic));
        var glyphs = new int[256];
        for (var code = 0; code < 256; code++)
            glyphs[code] = program is null ? -1 : GlyphOf(program, code, names[code], symbolic, substitute is not null);

        var missing = (float)Number(reader, descriptor, "MissingWidth", 0) / 1000;
        var stated = StatedWidths(reader, font, 0.001f, missing);
        var widths = new float[256];
        var fits = new float[256];
        for (var code = 0; code < 256; code++)
        {
            var advance = program is TrueTypeProgram trueType && glyphs[code] > 0 ? trueType.Font.AdvanceWidth((ushort)glyphs[code]) / (float)trueType.Font.UnitsPerEm : 0f;
            widths[code] = stated?[code] ?? (advance > 0 ? advance : AssumedWidth);
            fits[code] = substitute is not null && stated is not null && advance > 0 && stated[code] > 0 ? stated[code] / advance : 1f;
        }

        return new SimpleFont(program, glyphs, widths, fits);
    }

    // Before the encoding the file names: the program's own encoding for a Type 1 or CFF program, StandardEncoding for a
    // non-symbolic font drawn with a substitute, nothing for TrueType, whose codes go through its cmap.
    private static string?[] InitialNames(IGlyphProgram? program, TrueTypeFont? substitute, bool symbolic) => program switch
    {
        Type1Font type1 => type1.BuiltInEncoding ?? (string?[])GlyphNames.Standard.Clone(),
        CffProgram cff => cff.Font.BuiltInEncoding(),
        _ when substitute is not null && !symbolic => (string?[])GlyphNames.Standard.Clone(),
        _ => new string?[256],
    };

    private static int GlyphOf(IGlyphProgram program, int code, string? name, bool symbolic, bool substituted)
    {
        switch (program)
        {
            case Type1Font type1:
                return name is null ? -1 : type1.GlyphByName(name);
            case CffProgram cff:
                if (cff.Font.IsCidKeyed)
                    return cff.Font.GlyphByCid(code);
                return name is null ? -1 : cff.Font.GlyphByName(name);
            case TrueTypeProgram trueType when substituted:
            {
                var codePoint = CodePointOf(name);
                return trueType.Font.GlyphId(codePoint >= 0 ? codePoint : code);
            }

            case TrueTypeProgram trueType:
                return TrueTypeGlyph(trueType.Font, code, name, symbolic);
            default:
                return -1;
        }
    }

    // A simple TrueType font's glyph (§9.6.6.4, and what readers do past it): a non-symbolic font through the glyph name's
    // Unicode value in the (3,1) cmap; a symbolic one through (3,0), its code alone or in one of the private-use rows a
    // symbol font maps it to; then (1,0) by the code; then the code as Unicode; a program with no cmap at all takes the code
    // as the glyph id. An OpenType program with CFF outlines that still finds nothing is asked for the name.
    private static int TrueTypeGlyph(TrueTypeFont font, int code, string? name, bool symbolic)
    {
        if (!symbolic && font.HasUnicodeCmap && CodePointOf(name) is >= 0 and var codePoint && font.GlyphId(codePoint) is > 0 and var byName)
            return byName;
        foreach (var row in (ReadOnlySpan<int>)[0, 0xF000, 0xF100, 0xF200])
        {
            if (font.GlyphIdInSubtable(3, 0, row | code) is > 0 and var bySymbol)
                return bySymbol;
        }

        if (font.GlyphIdInSubtable(1, 0, code) is > 0 and var byMac)
            return byMac;
        if (font.HasUnicodeCmap && font.GlyphId(code) is > 0 and var byCode)
            return byCode;
        if (font.IsCff && name is not null && font.Cff.GlyphByName(name) is > 0 and var byCffName)
            return byCffName;
        var hasAnyCmap = font.HasUnicodeCmap || font.GlyphIdInSubtable(3, 0, 0) >= 0 || font.GlyphIdInSubtable(1, 0, 0) >= 0;
        return hasAnyCmap ? 0 : code;
    }
}
