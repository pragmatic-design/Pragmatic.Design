using System.Numerics;
using Pragmatic.Imaging.Codecs.Fonts;
using Pragmatic.Pdf.Extraction;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Rendering.Fonts;

/// <summary>
///     Builds the font a page renderer draws with from a font dictionary: Type 3 procedures, a composite font's CMap and
///     descendant, or a simple font's encoding, each with its embedded program (Type 1, TrueType, OpenType, bare CFF) or, when
///     there is none or it cannot be read, a substitute face. A font always comes back: one with nothing to draw still
///     advances its text.
/// </summary>
internal static partial class RenderFontLoader
{
    public static RenderFont Load(PdfDocumentReader reader, PdfDictionary font)
    {
        var subtype = reader.Get<PdfName>(font, "Subtype")?.Value;
        if (subtype == "Type3")
            return LoadType3(reader, font);
        try
        {
            return subtype == "Type0" ? LoadComposite(reader, font, embedded: true) : LoadSimple(reader, font, embedded: true);
        }
        catch (Exception e) when (e is FontFormatException or IndexOutOfRangeException or ArgumentOutOfRangeException)
        {
            // A program that parsed but whose tables break when its glyphs are looked up: the font as if it embedded none.
            return subtype == "Type0" ? LoadComposite(reader, font, embedded: false) : LoadSimple(reader, font, embedded: false);
        }
    }

    private static Type3Font LoadType3(PdfDocumentReader reader, PdfDictionary font)
    {
        var matrix = Matrix(reader, reader.Get<PdfArray>(font, "FontMatrix")) ?? new Matrix3x2(0.001f, 0, 0, 0.001f, 0, 0);
        var names = EncodingNames(reader, font, new string?[256]);
        var procedures = new PdfStream?[256];
        if (reader.Get<PdfDictionary>(font, "CharProcs") is { } charProcs)
        {
            for (var code = 0; code < 256; code++)
            {
                if (names[code] is { } name)
                    procedures[code] = reader.Resolve(charProcs[name]) as PdfStream;
            }
        }

        var widths = StatedWidths(reader, font, matrix.M11, 0f) ?? new float[256];
        return new Type3Font(procedures, widths, matrix, reader.Get<PdfDictionary>(font, "Resources"));
    }

    /// <summary>The program a descriptor embeds, or null when it embeds none or one too damaged to read.</summary>
    private static IGlyphProgram? Program(PdfDocumentReader reader, PdfDictionary? descriptor, bool embedded)
    {
        if (!embedded)
            return null;
        try
        {
            if (reader.Get<PdfStream>(descriptor, "FontFile2") is { } trueType)
                return TrueType(trueType.Decode());
            if (reader.Get<PdfStream>(descriptor, "FontFile") is { } type1)
                return Type1Font.Parse(type1.Decode().Span);
            if (reader.Get<PdfStream>(descriptor, "FontFile3") is { } file3)
            {
                return reader.Get<PdfName>(file3, "Subtype")?.Value == "OpenType"
                    ? TrueType(file3.Decode())
                    : new CffProgram(CffFont.Parse(file3.Decode()));
            }
        }
        catch (Exception e) when (e is FontFormatException or PdfReadException or IndexOutOfRangeException or ArgumentOutOfRangeException)
        {
            return null; // drawn with a substitute; a limit is not damage, and goes up to the caller
        }

        return null;
    }

    // An OpenType program's CFF table is parsed here, where its damage still means a substitute, not later when a glyph is drawn.
    private static TrueTypeProgram TrueType(ReadOnlyMemory<byte> data)
    {
        var font = TrueTypeFont.Parse(data);
        if (font.IsCff && font.Cff.GlyphCount == 0)
            throw new FontFormatException("The OpenType program's CFF table holds no glyphs.");
        return new TrueTypeProgram(font);
    }

    /// <summary>
    ///     The glyph names of a simple font's codes: <paramref name="initial" /> (the base encoding or the program's own), the
    ///     encoding named in its place, then the Differences over it (§9.6.6).
    /// </summary>
    private static string?[] EncodingNames(PdfDocumentReader reader, PdfDictionary font, string?[] initial)
    {
        var encoding = reader.Resolve(font["Encoding"]);
        var baseName = encoding as PdfName ?? (encoding is PdfDictionary e ? reader.Get<PdfName>(e, "BaseEncoding") : null);
        var names = baseName?.Value switch
        {
            "WinAnsiEncoding" => (string?[])GlyphNames.WinAnsi.Clone(),
            "MacRomanEncoding" => (string?[])GlyphNames.MacRoman.Clone(),
            "StandardEncoding" => (string?[])GlyphNames.Standard.Clone(),
            _ => initial,
        };
        if (encoding is PdfDictionary dictionary && reader.Get<PdfArray>(dictionary, "Differences") is { } differences)
        {
            var code = 0;
            for (var i = 0; i < differences.Count; i++)
            {
                switch (reader.Resolve(differences[i]))
                {
                    case PdfNumber number:
                        code = (int)number.Value;
                        break;
                    case PdfName name when code is >= 0 and < 256:
                        names[code++] = name.Value;
                        break;
                }
            }
        }

        return names;
    }

    /// <summary>The widths <c>FirstChar</c> and <c>Widths</c> state, each times <paramref name="scale" />, <paramref name="missing" /> for the rest; null without <c>Widths</c>.</summary>
    private static float[]? StatedWidths(PdfDocumentReader reader, PdfDictionary font, float scale, float missing)
    {
        if (reader.Get<PdfArray>(font, "Widths") is not { Count: > 0 } array)
            return null;
        var widths = new float[256];
        Array.Fill(widths, missing);
        var first = (int)(reader.Get<PdfNumber>(font, "FirstChar")?.Value ?? 0);
        for (var i = 0; i < array.Count && first + i < 256; i++)
        {
            if (first + i >= 0 && reader.Resolve(array[i]) is PdfNumber width && double.IsFinite(width.Value))
                widths[first + i] = (float)width.Value * scale;
        }

        return widths;
    }

    private static Matrix3x2? Matrix(PdfDocumentReader reader, PdfArray? array)
    {
        if (array is not { Count: 6 })
            return null;
        var v = new float[6];
        for (var i = 0; i < 6; i++)
        {
            if (reader.Resolve(array[i]) is not PdfNumber number || !float.IsFinite((float)number.Value))
                return null;
            v[i] = (float)number.Value;
        }

        return new Matrix3x2(v[0], v[1], v[2], v[3], v[4], v[5]);
    }

    /// <summary>The code point a glyph name stands for, or -1.</summary>
    private static int CodePointOf(string? name) => name is not null ? CodePointOfText(GlyphNames.ToText(name)) : -1;

    /// <summary>The first code point of a text, or -1 for none or a lone surrogate.</summary>
    private static int CodePointOfText(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return -1;
        if (!char.IsSurrogate(text[0]))
            return text[0];
        return char.IsSurrogatePair(text, 0) ? char.ConvertToUtf32(text, 0) : -1;
    }

    private static double Number(PdfDocumentReader reader, PdfDictionary? dictionary, string key, double fallback) =>
        reader.Get<PdfNumber>(dictionary, key)?.Value is { } value && double.IsFinite(value) ? value : fallback;
}
