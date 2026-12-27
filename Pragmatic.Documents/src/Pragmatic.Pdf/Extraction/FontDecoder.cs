using Pragmatic.Imaging.Codecs.Fonts;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Extraction;

/// <summary>
///     Turns the bytes of a text-showing operator into text and advances for one font dictionary (ISO 32000-1 §9.6–9.7,
///     §9.10): simple fonts through their encoding (base encoding, Differences, ToUnicode), composite fonts through their CMap
///     and the descendant's widths and ToUnicode, or the embedded program's cmap when there is no ToUnicode.
/// </summary>
internal sealed class FontDecoder
{
    private const double DefaultWidth = 0.5; // what is assumed for a standard-14 font without /Widths

    private readonly CMap? _encoding; // composite: bytes → code → CID
    private readonly CMap? _toUnicode;
    private readonly string?[]? _simpleText; // simple: code → text, from the encoding
    private readonly double[]? _simpleWidths; // simple: code → advance, NaN where missing
    private readonly double _missingWidth;
    private readonly CidWidths? _cidWidths;
    private readonly double _defaultCidWidth;
    private readonly bool _composite;
    private readonly TrueTypeFont? _program; // composite without ToUnicode: the embedded font's cmap, read backwards
    private readonly byte[]? _cidToGid;

    public FontDecoder(PdfDocumentReader reader, PdfDictionary font)
    {
        var subtype = reader.Get<PdfName>(font, "Subtype")?.Value;
        _composite = subtype == "Type0";
        if (reader.Get<PdfStream>(font, "ToUnicode") is { } toUnicode)
            _toUnicode = TryParse(toUnicode);

        if (_composite)
        {
            // Identity-H/V, a predefined CMap not shipped, or an embedded one too damaged to read: two-byte identity.
            _encoding = reader.Resolve(font["Encoding"]) is PdfStream stream ? TryParse(stream) ?? CMap.Identity : CMap.Identity;
            var descendant = reader.Get<PdfArray>(font, "DescendantFonts") is { Count: > 0 } descendants ? reader.Resolve(descendants[0]) as PdfDictionary : null;
            _defaultCidWidth = (reader.Get<PdfNumber>(descendant, "DW")?.Value ?? 1000) / 1000;
            if (reader.Get<PdfArray>(descendant, "W") is { } w)
                _cidWidths = new CidWidths(reader, w);
            if (_toUnicode is null || !_toUnicode.HasText)
            {
                var cidDescriptor = reader.Get<PdfDictionary>(descendant, "FontDescriptor");
                _program = ParseProgram(reader.Get<PdfStream>(cidDescriptor, "FontFile2") ?? reader.Get<PdfStream>(cidDescriptor, "FontFile3"));
                if (reader.Get<PdfStream>(descendant, "CIDToGIDMap") is { } map)
                    _cidToGid = map.Decode().ToArray();
            }

            return;
        }

        var descriptor = reader.Get<PdfDictionary>(font, "FontDescriptor");
        var flags = (int)(reader.Get<PdfNumber>(descriptor, "Flags")?.Value ?? 0);
        var symbolic = (flags & 4) != 0 && (flags & 32) == 0;
        _missingWidth = (reader.Get<PdfNumber>(descriptor, "MissingWidth")?.Value ?? 0) / 1000;
        _simpleText = SimpleText(reader, font, descriptor, symbolic);

        var scale = 0.001;
        if (subtype == "Type3" && reader.Get<PdfArray>(font, "FontMatrix") is { Count: 6 } matrix && reader.Resolve(matrix[0]) is PdfNumber a)
            scale = a.Value;
        if (reader.Get<PdfArray>(font, "Widths") is { Count: > 0 } widths)
        {
            _simpleWidths = new double[256];
            Array.Fill(_simpleWidths, double.NaN);
            var first = (int)(reader.Get<PdfNumber>(font, "FirstChar")?.Value ?? 0);
            for (var i = 0; i < widths.Count && first + i < 256; i++)
            {
                if (first + i >= 0 && reader.Resolve(widths[i]) is PdfNumber width)
                    _simpleWidths[first + i] = width.Value * scale;
            }
        }
    }

    /// <summary>
    ///     A simple font's code-to-text table: the base encoding named (or the Type 1 program's own, for a symbolic font or one
    ///     that names none; Standard otherwise, which also stands in for a symbolic TrueType's built-in encoding), then the
    ///     Differences over it.
    /// </summary>
    private static string?[] SimpleText(PdfDocumentReader reader, PdfDictionary font, PdfDictionary? descriptor, bool symbolic)
    {
        var encodingObject = reader.Resolve(font["Encoding"]);
        var names = (string?[])GlyphNames.Standard.Clone();
        var baseName = encodingObject as PdfName ?? (encodingObject is PdfDictionary e ? reader.Get<PdfName>(e, "BaseEncoding") : null);
        if (baseName is null && (symbolic || encodingObject is null) && reader.Get<PdfStream>(descriptor, "FontFile") is { } type1 && Type1Encoding.Read(type1.Decode().Span) is { } builtIn)
            names = builtIn;
        if (baseName?.Value == "WinAnsiEncoding")
            names = (string?[])GlyphNames.WinAnsi.Clone();
        else if (baseName?.Value == "MacRomanEncoding")
            names = (string?[])GlyphNames.MacRoman.Clone();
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

        var text = new string?[256];
        for (var c = 0; c < 256; c++)
            text[c] = names[c] is { } name ? GlyphNames.ToText(name) : null;
        return text;
    }

    /// <summary>
    ///     A CMap stream read, or null when it is damaged past reading: the font then decodes as if it had none, through its
    ///     encoding. A limit is not damage, and goes up to the caller.
    /// </summary>
    private static CMap? TryParse(PdfStream stream)
    {
        try
        {
            return CMap.Parse(stream.Decode().Span);
        }
        catch (PdfReadException)
        {
            return null;
        }
    }

    private static TrueTypeFont? ParseProgram(PdfStream? stream)
    {
        if (stream is null)
            return null;
        try
        {
            return TrueTypeFont.Parse(stream.Decode());
        }
        catch (Exception e) when (e is FontFormatException or PdfReadException or ArgumentOutOfRangeException or IndexOutOfRangeException)
        {
            return null; // a bare CFF (FontFile3/Type1C) or a broken program: no cmap to read, so no text for its glyphs
        }
    }

    /// <summary>The text of a CID through the embedded program: CID to glyph through CIDToGIDMap, glyph to code point through the cmap.</summary>
    private string TextFromProgram(int cid)
    {
        if (_program is null)
            return "";
        var glyph = cid;
        if (_cidToGid is not null)
            glyph = cid * 2 + 1 < _cidToGid.Length ? (_cidToGid[cid * 2] << 8) | _cidToGid[cid * 2 + 1] : 0;
        if (glyph is <= 0 or > 0xFFFF)
            return "";
        var codepoint = _program.CodepointOf((ushort)glyph);
        return codepoint is < 0 or > 0x10FFFF or (>= 0xD800 and <= 0xDFFF) ? "" : char.ConvertFromUtf32(codepoint);
    }

    /// <summary>Decodes a shown string into its codes, in order.</summary>
    public void Decode(ReadOnlySpan<byte> bytes, List<DecodedCode> into)
    {
        if (_composite)
        {
            var encoding = _encoding!;
            while (bytes.Length > 0)
            {
                var taken = encoding.NextCode(bytes, out var code);
                var cid = encoding.ToCid(code);
                var text = _toUnicode?.ToText(code) ?? TextFromProgram(cid);
                var width = _cidWidths?.Of(cid) ?? _defaultCidWidth;
                into.Add(new DecodedCode(text, width, taken == 1 && code == 32));
                bytes = bytes[taken..];
            }

            return;
        }

        foreach (var code in bytes)
        {
            var text = _toUnicode?.ToText(code) ?? _simpleText![code] ?? "";
            double width;
            if (_simpleWidths is null)
                width = DefaultWidth;
            else if (double.IsNaN(_simpleWidths[code]))
                width = _missingWidth;
            else
                width = _simpleWidths[code];
            into.Add(new DecodedCode(text, width, code == 32));
        }
    }
}
