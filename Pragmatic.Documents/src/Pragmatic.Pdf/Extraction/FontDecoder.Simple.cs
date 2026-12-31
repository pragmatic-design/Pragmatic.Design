using Pragmatic.Pdf.Extraction.Tables;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Extraction;

// Simple fonts (§9.6): the code-to-name table the encoding gives, the text of each name, and the widths, from /Widths or,
// for a standard font that has none, from its AFM metrics.
internal sealed partial class FontDecoder
{
    /// <summary>
    ///     A simple font's code-to-glyph-name table: the base encoding named; with none, the program's own encoding for a
    ///     symbolic font or one that names no encoding (a Type 1, CFF or TrueType program's, or the AFM built-in of Symbol
    ///     and ZapfDingbats), Standard otherwise and where the program names nothing; then the Differences over it.
    /// </summary>
    private static string?[] EncodingNames(PdfDocumentReader reader, PdfDictionary font, PdfDictionary? descriptor, bool symbolic, StandardFontMetrics? standard)
    {
        var encodingObject = reader.Resolve(font["Encoding"]);
        var baseName = encodingObject as PdfName ?? (encodingObject is PdfDictionary e ? reader.Get<PdfName>(e, "BaseEncoding") : null);
        var names = baseName?.Value switch
        {
            "WinAnsiEncoding" => (string?[])GlyphNames.WinAnsi.Clone(),
            "MacRomanEncoding" => (string?[])GlyphNames.MacRoman.Clone(),
            "StandardEncoding" => (string?[])GlyphNames.Standard.Clone(),
            _ => BuiltInNames(reader, descriptor, symbolic || encodingObject is null, standard),
        };
        if (encodingObject is PdfDictionary encoding && reader.Get<PdfArray>(encoding, "Differences") is { } differences)
        {
            var code = 0;
            for (var i = 0; i < differences.Count; i++)
            {
                switch (reader.Resolve(differences[i]))
                {
                    case PdfNumber number:
                        code = (int)number.Value;
                        break;
                    // A .notdef over the space code keeps the space: producers write it there meaning "no change", and
                    // MuPDF, PdfPig and pdf.js all read the words apart (pdf.js issue 4304).
                    case PdfName { Value: ".notdef" } when code == 32 && names[32] == "space":
                        code++;
                        break;
                    case PdfName name when code is >= 0 and < 256:
                        names[code++] = name.Value;
                        break;
                }
            }
        }

        return names;
    }

    private static string?[] BuiltInNames(PdfDocumentReader reader, PdfDictionary? descriptor, bool ownEncoding, StandardFontMetrics? standard)
    {
        if (ownEncoding && reader.Get<PdfStream>(descriptor, "FontFile") is { } type1 && Type1Encoding.Read(type1.Decode().Span) is { } builtIn)
            return builtIn;
        var names = (string?[])GlyphNames.Standard.Clone();
        if (ownEncoding && FontProgramNames.Read(reader, descriptor) is { } program)
        {
            for (var code = 0; code < 256; code++)
                names[code] = program[code] ?? names[code];
            return names;
        }

        if (standard is { Name: "Symbol" or "ZapfDingbats" })
            return (string?[])standard.BuiltInEncoding().Clone();
        return names;
    }

    private static readonly System.Buffers.SearchValues<char> Letters =
        System.Buffers.SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz");

    /// <summary>
    ///     The text of a glyph named for its own code, letters then that code in decimal (<c>a49</c>, <c>g224</c>), as TeX's
    ///     bitmap Type 3 fonts name them: the code read as Latin-1, as MuPDF reads it. A number other than the code, or a
    ///     control code, says nothing about the character.
    /// </summary>
    private static string? NamedForItsCode(string name, int code)
    {
        var digits = name.AsSpan().IndexOfAnyInRange('0', '9');
        if (digits <= 0 || name.AsSpan(0, digits).ContainsAnyExcept(Letters)
            || !int.TryParse(name.AsSpan(digits), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number)
            || number != code || code is < 0x20 or (>= 0x7F and < 0xA0))
            return null;
        return ((char)code).ToString();
    }

    /// <summary>The text of each code's glyph name; ZapfDingbats names (<c>a1</c>…) read through their own list.</summary>
    private static string?[] SimpleText(string?[] names, StandardFontMetrics? standard)
    {
        var dingbats = standard?.Name == "ZapfDingbats";
        var text = new string?[256];
        for (var c = 0; c < 256; c++)
        {
            if (names[c] is { } name)
                text[c] = (dingbats ? AdobeGlyphList.DingbatToText(name) : null) ?? GlyphNames.ToText(name) ?? NamedForItsCode(name, c);
        }

        return text;
    }

    /// <summary>
    ///     The advance of each code, in text space units (a Type 3 font's through its matrix), NaN where /Widths gives none;
    ///     a standard font without /Widths measured by its AFM metrics; null when there is neither.
    /// </summary>
    private static double[]? SimpleWidths(PdfDocumentReader reader, PdfDictionary font, StandardFontMetrics? standard, string?[] names)
    {
        var scale = 0.001;
        if (reader.Get<PdfName>(font, "Subtype")?.Value == "Type3" && reader.Get<PdfArray>(font, "FontMatrix") is { Count: 6 } matrix && reader.Resolve(matrix[0]) is PdfNumber a)
            scale = a.Value;
        if (reader.Get<PdfArray>(font, "Widths") is { Count: > 0 } widths)
        {
            var stated = new double[256];
            Array.Fill(stated, double.NaN);
            var first = (int)(reader.Get<PdfNumber>(font, "FirstChar")?.Value ?? 0);
            for (var i = 0; i < widths.Count && first + i < 256; i++)
            {
                if (first + i >= 0 && reader.Resolve(widths[i]) is PdfNumber width)
                    stated[first + i] = width.Value * scale;
            }

            return stated;
        }

        if (standard is null)
            return null;
        var measured = new double[256];
        for (var code = 0; code < 256; code++)
            measured[code] = names[code] is { } name && standard.WidthOf(name) is { } width ? width / 1000.0 : double.NaN;
        return measured;
    }

    /// <summary>
    ///     The ascent and descent, in ems: the descriptor's /Ascent and /Descent when they make sense (ascent above the
    ///     baseline, descent not), else the standard font's, else what is assumed.
    /// </summary>
    private void ReadAscentAndDescent(PdfDocumentReader reader, PdfDictionary? descriptor, StandardFontMetrics? standard)
    {
        var ascent = reader.Get<PdfNumber>(descriptor, "Ascent")?.Value;
        var descent = reader.Get<PdfNumber>(descriptor, "Descent")?.Value;
        if (ascent is > 0 and < 3000 && descent is <= 0 and > -3000)
        {
            Ascent = ascent.Value / 1000;
            Descent = descent.Value / 1000;
        }
        else if (standard is not null)
        {
            Ascent = standard.Ascender / 1000.0;
            Descent = standard.Descender / 1000.0;
        }
    }
}
