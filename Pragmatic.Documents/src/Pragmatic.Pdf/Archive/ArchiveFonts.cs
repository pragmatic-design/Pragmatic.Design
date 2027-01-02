using Pragmatic.Imaging.Codecs.Fonts;
using Pragmatic.Pdf.Extraction;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Rendering.Fonts;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Pdf.Archive;

/// <summary>
///     The fonts of a PDF/A conversion: which a file embeds, which it does not and can get a substitute for (a simple,
///     non-symbolic font, drawn with the Liberation face metric-compatible with it), and which it cannot. A substitute is
///     embedded whole, as a TrueType font with the WinAnsi encoding and the differences the original's encoding needs, so the
///     codes on the page keep their glyphs, and widths read from the program, as PDF/A asks them to agree with it.
/// </summary>
internal sealed class ArchiveFonts(PdfDocumentReader reader)
{
    private const int FixedPitch = 1;
    private const int Serif = 2;
    private const int Symbolic = 4;
    private const int NonSymbolic = 32;
    private const int Italic = 64;

    private readonly Dictionary<TrueTypeFont, PdfReference> _programs = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    ///     Null when the font needs nothing; the substitute when it can be embedded in its place; or, through
    ///     <paramref name="blocked" />, why it cannot.
    /// </summary>
    public TrueTypeFont? Substitute(PdfDictionary font, out string? blocked)
    {
        blocked = null;
        var subtype = reader.Get<PdfName>(font, "Subtype")?.Value;
        if (subtype == "Type3")
            return null;
        if (subtype == "Type0")
        {
            var descendant = reader.Get<PdfArray>(font, "DescendantFonts") is { Count: > 0 } descendants ? reader.Resolve(descendants[0]) as PdfDictionary : null;
            if (!IsEmbedded(reader.Get<PdfDictionary>(descendant, "FontDescriptor")))
                blocked = "is a composite font the file does not embed, and no substitute is embedded for one: its codes name glyphs of that program only";
            return null;
        }

        var descriptor = reader.Get<PdfDictionary>(font, "FontDescriptor");
        if (IsEmbedded(descriptor))
            return null;
        var flags = (int)(reader.Get<PdfNumber>(descriptor, "Flags")?.Value ?? NonSymbolic);
        var baseFont = reader.Get<PdfName>(font, "BaseFont")?.Value;
        var weight = reader.Get<PdfNumber>(descriptor, "FontWeight")?.Value ?? 400;
        var italicAngle = reader.Get<PdfNumber>(descriptor, "ItalicAngle")?.Value ?? 0;
        var substitute = SubstituteFonts.For(baseFont, flags, weight, italicAngle);
        if (substitute is null || (flags & Symbolic) != 0 && (flags & NonSymbolic) == 0)
            blocked = "is a symbolic font the file does not embed: its codes mean glyphs of that program, which no substitute has";
        return blocked is null ? substitute : null;
    }

    /// <summary>Makes a copy of a simple font dictionary a TrueType font embedding <paramref name="substitute" />.</summary>
    public void Embed(PdfDictionary copy, PdfDictionary original, TrueTypeFont substitute, IPdfObjectWriter file)
    {
        var names = EncodingNames(original);
        var differences = new PdfArray();
        var last = -2;
        for (var code = 0; code < 256; code++)
        {
            if (names[code] is not { } name || name == GlyphNames.WinAnsi[code])
                continue;
            if (code != last + 1)
                differences.Add(code);
            differences.Add(new PdfName(name));
            last = code;
        }

        var scale = 1000.0 / substitute.UnitsPerEm;
        var widths = new PdfArray(256);
        for (var code = 0; code < 256; code++)
        {
            var name = names[code] ?? GlyphNames.WinAnsi[code];
            var text = name is null ? null : GlyphNames.ToText(name);
            var glyph = text is { Length: > 0 } ? substitute.GlyphId(char.ConvertToUtf32(text, 0)) : (ushort)0;
            widths.Add(glyph == 0 ? 0 : Math.Round(substitute.AdvanceWidth(glyph) * scale, 2));
        }

        var encoding = new PdfDictionary().Set("Type", "Encoding").Set("BaseEncoding", "WinAnsiEncoding");
        if (differences.Count > 0)
            encoding.Set("Differences", differences);

        copy.Set("Subtype", "TrueType")
            .Set("BaseFont", substitute.PostScriptName)
            .Set("FirstChar", 0)
            .Set("LastChar", 255)
            .Set("Widths", widths)
            .Set("Encoding", encoding)
            .Set("FontDescriptor", Descriptor(substitute, scale, file));
    }

    private static bool IsEmbedded(PdfDictionary? descriptor)
        => descriptor is not null && (descriptor["FontFile"] is not null || descriptor["FontFile2"] is not null || descriptor["FontFile3"] is not null);

    private PdfReference Descriptor(TrueTypeFont font, double scale, IPdfObjectWriter file)
    {
        if (!_programs.TryGetValue(font, out var program))
        {
            program = file.WriteStream(new PdfDictionary().Set("Length1", font.Data.Length), font.Data.Span);
            _programs[font] = program;
        }

        var name = font.PostScriptName;
        var flags = NonSymbolic;
        if (name.Contains("Mono", StringComparison.Ordinal))
            flags |= FixedPitch;
        if (name.Contains("Serif", StringComparison.Ordinal))
            flags |= Serif;
        if (font.IsItalic)
            flags |= Italic;
        return file.Write(new PdfDictionary()
            .Set("Type", "FontDescriptor")
            .Set("FontName", name)
            .Set("Flags", flags)
            .Set("FontBBox", PdfArray.OfNumbers(font.XMin * scale, font.YMin * scale, font.XMax * scale, font.YMax * scale))
            .Set("ItalicAngle", font.ItalicAngle)
            .Set("Ascent", font.Ascender * scale)
            .Set("Descent", font.Descender * scale)
            .Set("CapHeight", font.CapHeight * scale)
            .Set("StemV", font.WeightClass >= 600 ? 120 : 80)
            .Set("FontFile2", program));
    }

    /// <summary>
    ///     The glyph name each code of a simple font the file does not embed stands for: the base encoding it names (Standard
    ///     when it names none, as a non-symbolic font's own), then its differences.
    /// </summary>
    private string?[] EncodingNames(PdfDictionary font)
    {
        var encodingObject = reader.Resolve(font["Encoding"]);
        var baseName = encodingObject as PdfName ?? (encodingObject is PdfDictionary e ? reader.Get<PdfName>(e, "BaseEncoding") : null);
        var names = (string?[])(baseName?.Value switch
        {
            "WinAnsiEncoding" => GlyphNames.WinAnsi,
            "MacRomanEncoding" => GlyphNames.MacRoman,
            _ => GlyphNames.Standard,
        }).Clone();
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
                    case PdfName name when code is >= 0 and < 256:
                        names[code++] = name.Value;
                        break;
                }
            }
        }

        return names;
    }
}
