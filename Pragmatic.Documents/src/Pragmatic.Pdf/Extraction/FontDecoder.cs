using Pragmatic.Imaging.Codecs.Fonts;
using Pragmatic.Pdf.Extraction.Tables;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Extraction;

/// <summary>
///     Turns the bytes of a text-showing operator into text and advances for one font dictionary (ISO 32000-1 §9.6–9.7,
///     §9.10): simple fonts through their encoding (base encoding, Differences, ToUnicode), composite fonts through their CMap
///     and the descendant's widths and ToUnicode, or the embedded program's cmap when there is no ToUnicode.
/// </summary>
internal sealed partial class FontDecoder
{
    // What is assumed for a font that states no widths and is not one of the standard 14, and for a font that states no
    // ascent and descent and has no metrics to take them from.
    private const double DefaultWidth = 0.5;
    public const double AssumedAscent = 0.8;
    public const double AssumedDescent = -0.2;

    private readonly CMap? _encoding; // composite: bytes → code → CID
    private readonly CMap? _toUnicode;
    private readonly bool _identityText; // ToUnicode named Identity-H/-V: each code is its own UTF-16 unit
    private readonly string?[]? _simpleText; // simple: code → text, from the encoding
    private readonly double[]? _simpleWidths; // simple: code → advance, NaN where missing
    private readonly double _missingWidth;
    private readonly CidWidths? _cidWidths;
    private readonly double _defaultCidWidth;
    private readonly bool _composite;
    private readonly TrueTypeFont? _program; // composite without ToUnicode: the embedded font's cmap, read backwards
    private readonly byte[]? _cidToGid;
    private readonly CMapRuns? _collection; // composite over an Adobe character collection: CID → Unicode
    private readonly bool _vertical; // composite with a vertical CMap (WMode 1)
    private readonly CidVerticalMetrics? _verticalMetrics; // W2
    private readonly (double Vy, double W1) _defaultVertical = (0.88, -1); // DW2, ISO 32000-1 Table 117

    /// <summary>The <c>/BaseFont</c>, or an empty string.</summary>
    public string Name { get; }

    /// <summary>Whether the font writes vertically: a composite font whose CMap has WMode 1 (§9.7.4.3).</summary>
    public bool Vertical => _vertical;

    /// <summary>How far the glyphs rise above the baseline, in ems: the descriptor's /Ascent, or the standard font's ascender.</summary>
    public double Ascent { get; private set; } = AssumedAscent;

    /// <summary>How far they reach below it, in ems, negative: the descriptor's /Descent, or the standard font's descender.</summary>
    public double Descent { get; private set; } = AssumedDescent;

    public FontDecoder(PdfDocumentReader reader, PdfDictionary font)
    {
        var subtype = reader.Get<PdfName>(font, "Subtype")?.Value;
        _composite = subtype == "Type0";
        Name = reader.Get<PdfName>(font, "BaseFont")?.Value ?? "";
        // A ToUnicode named Identity-H or -V, where a stream belongs, says the codes are UTF-16 already: MuPDF and pdf.js
        // read it so, and producers write it for exactly that.
        switch (reader.Resolve(font["ToUnicode"]))
        {
            case PdfStream toUnicode:
                _toUnicode = TryParse(toUnicode);
                break;
            case PdfName { Value: "Identity-H" or "Identity-V" }:
                _identityText = true;
                break;
        }

        if (_composite)
        {
            // A predefined CMap by name, or an embedded one; a name not predefined, or a stream too damaged to read: identity.
            _encoding = reader.Resolve(font["Encoding"]) switch
            {
                PdfName name => CMap.Predefined(name.Value) ?? CMap.Identity,
                PdfStream stream => TryParse(stream) ?? CMap.Identity,
                _ => CMap.Identity,
            };
            var descendant = reader.Get<PdfArray>(font, "DescendantFonts") is { Count: > 0 } descendants ? reader.Resolve(descendants[0]) as PdfDictionary : null;
            _collection = CollectionText(reader, descendant);
            _vertical = _encoding.Vertical;
            if (_vertical)
            {
                if (reader.Get<PdfArray>(descendant, "DW2") is { Count: 2 } dw2 && reader.Resolve(dw2[0]) is PdfNumber vy && reader.Resolve(dw2[1]) is PdfNumber w1)
                    _defaultVertical = (vy.Value / 1000, w1.Value / 1000);
                if (reader.Get<PdfArray>(descendant, "W2") is { } w2)
                    _verticalMetrics = new CidVerticalMetrics(reader, w2);
            }
            _defaultCidWidth = (reader.Get<PdfNumber>(descendant, "DW")?.Value ?? 1000) / 1000;
            if (reader.Get<PdfArray>(descendant, "W") is { } w)
                _cidWidths = new CidWidths(reader, w);
            ReadAscentAndDescent(reader, reader.Get<PdfDictionary>(descendant, "FontDescriptor"), null);
            if ((_toUnicode is null || !_toUnicode.HasText) && _collection is null && !_identityText)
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
        var standard = StandardFonts.Find(Name);
        ReadAscentAndDescent(reader, descriptor, standard);
        var names = EncodingNames(reader, font, descriptor, symbolic, standard);
        _simpleText = SimpleText(names, standard);

        _simpleWidths = SimpleWidths(reader, font, subtype == "Type3" ? null : standard, names);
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

    /// <summary>
    ///     The table of the descendant's character collection when it is one of Adobe's (ISO 32000-1 §9.10.2: Adobe-GB1,
    ///     -CNS1, -Japan1, -Korea1, and Adobe-KR), whose CIDs mean the same glyph in every font that declares it.
    /// </summary>
    private static CMapRuns? CollectionText(PdfDocumentReader reader, PdfDictionary? descendant)
    {
        var info = reader.Get<PdfDictionary>(descendant, "CIDSystemInfo");
        if (reader.Get<PdfString>(info, "Registry") is not { } registry || reader.Get<PdfString>(info, "Ordering") is not { } ordering
            || !registry.Bytes.Span.SequenceEqual("Adobe"u8))
            return null;
        var name = System.Text.Encoding.ASCII.GetString(ordering.Bytes.Span);
        return name is "GB1" or "CNS1" or "Japan1" or "Korea1" or "KR" ? CMapRuns.Load($"Adobe-{name}-Unicode") : null;
    }

    private string? TextFromCollection(int cid) =>
        _collection?.Find(cid) is > 0 and var codepoint and <= 0x10FFFF and not (>= 0xD800 and <= 0xDFFF) ? char.ConvertFromUtf32(codepoint) : null;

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

    /// <summary>The code as a UTF-16 unit, when the ToUnicode is named Identity; a lone surrogate or a control is none.</summary>
    private string? IdentityText(int code) =>
        !_identityText || code is < 0x20 or > 0xFFFF or (>= 0xD800 and <= 0xDFFF) ? null : char.ConvertFromUtf32(code);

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
                var text = _toUnicode?.ToText(code) ?? IdentityText(code) ?? TextFromCollection(cid) ?? TextFromProgram(cid);
                var width = _cidWidths?.Of(cid) ?? _defaultCidWidth;
                if (_vertical)
                {
                    // Without a W2 entry: half the horizontal width across, DW2 down (§9.7.4.3).
                    var (w1, vx, vy) = _verticalMetrics?.Of(cid) ?? (_defaultVertical.W1, width / 2, _defaultVertical.Vy);
                    into.Add(new DecodedCode(text, width, taken == 1 && code == 32)
                    {
                        Length = taken, Vertical = true, VerticalAdvance = w1, VerticalOriginX = vx, VerticalOriginY = vy,
                    });
                }
                else
                {
                    into.Add(new DecodedCode(text, width, taken == 1 && code == 32) { Length = taken });
                }
                bytes = bytes[taken..];
            }

            return;
        }

        foreach (var code in bytes)
        {
            var text = _toUnicode?.ToText(code) ?? IdentityText(code) ?? _simpleText![code] ?? "";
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
