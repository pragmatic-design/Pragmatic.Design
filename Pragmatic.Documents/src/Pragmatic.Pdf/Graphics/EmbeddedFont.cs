using System.Text;
using Pragmatic.Imaging.Codecs.Fonts;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Pdf.Graphics;

/// <summary>
///     One font as a document embeds it: a Type0 font over a CIDFontType2 with the identity encoding, the
///     glyphs the document used renumbered in order of first use, so content streams address them by
///     subset id as they go and the font written at the end agrees with every page. With the subset come
///     the widths and a ToUnicode map, so the text can be extracted and searched.
/// </summary>
internal sealed class EmbeddedFont
{
    private readonly List<ushort> _order = [0]; // subset id → original glyph
    private readonly Dictionary<ushort, ushort> _index = new() { [0] = 0 }; // original glyph → subset id
    private readonly List<int> _codepoints = [-1]; // subset id → the code point it stood for first

    public EmbeddedFont(TrueTypeFont font, string resourceName, PdfReference reference)
    {
        Font = font;
        ResourceName = resourceName;
        Reference = reference;
    }

    public TrueTypeFont Font { get; }

    /// <summary>The name the page resources give it: <c>F1</c>, <c>F2</c>, …</summary>
    public string ResourceName { get; }

    /// <summary>The Type0 font dictionary, referenced by every page that uses the font.</summary>
    public PdfReference Reference { get; }

    public int GlyphCount => _order.Count;

    /// <summary>Records a glyph as used, with the code point it rendered, and returns the id the content stream shows it by.</summary>
    public ushort Use(ushort glyph, int codepoint)
    {
        if (_index.TryGetValue(glyph, out var id))
            return id;
        id = (ushort)_order.Count;
        _index[glyph] = id;
        _order.Add(glyph);
        _codepoints.Add(codepoint);
        return id;
    }

    /// <summary>Writes the font program, descriptor, CID font, ToUnicode map and the Type0 font itself.</summary>
    public void Write(IPdfObjectWriter file)
    {
        var tag = SubsetTag();
        var baseFont = tag + "+" + SanitizeName(Font.PostScriptName);
        var scale = 1000.0 / Font.UnitsPerEm;

        // TrueType outlines go as a subset font file (FontFile2); CFF outlines as a CID-keyed CFF (FontFile3).
        PdfReference fontFile;
        if (Font.IsCff)
        {
            var cff = Font.Cff.Subset(_order);
            fontFile = file.WriteStream(new PdfDictionary().Set("Subtype", "CIDFontType0C"), cff);
        }
        else
        {
            var subset = TrueTypeSubsetter.Subset(Font, _order);
            fontFile = file.WriteStream(new PdfDictionary().Set("Length1", subset.Length), subset);
        }

        var flags = 4; // symbolic: the font is addressed by glyph id, not through a standard encoding
        if (Font.IsItalic)
            flags |= 1 << 6;

        // CIDSet: one bit per CID the subset holds; the ids are 0..n−1, so the first n bits are set. PDF/A readers ask for it.
        var cidSet = new byte[(_order.Count + 7) / 8];
        for (var cid = 0; cid < _order.Count; cid++)
            cidSet[cid / 8] |= (byte)(0x80 >> (cid % 8));
        var cidSetStream = file.WriteStream(new PdfDictionary(), cidSet);

        var descriptor = file.Write(new PdfDictionary()
            .Set("Type", "FontDescriptor")
            .Set("FontName", baseFont)
            .Set("Flags", flags)
            .Set("FontBBox", PdfArray.OfNumbers(Font.XMin * scale, Font.YMin * scale, Font.XMax * scale, Font.YMax * scale))
            .Set("ItalicAngle", Font.ItalicAngle)
            .Set("Ascent", Font.Ascender * scale)
            .Set("Descent", Font.Descender * scale)
            .Set("CapHeight", Font.CapHeight * scale)
            .Set("StemV", Font.WeightClass >= 600 ? 120 : 80)
            .Set("CIDSet", cidSetStream)
            .Set(Font.IsCff ? "FontFile3" : "FontFile2", fontFile));

        // Subset ids are consecutive from 0: the whole width table is one run.
        var widths = new PdfArray(_order.Count);
        foreach (var original in _order)
            widths.Add(Math.Round(Font.AdvanceWidth(original) * scale, 2));

        var cidFontDictionary = new PdfDictionary()
            .Set("Type", "Font")
            .Set("Subtype", Font.IsCff ? "CIDFontType0" : "CIDFontType2")
            .Set("BaseFont", baseFont)
            .Set("CIDSystemInfo", new PdfDictionary()
                .Set("Registry", new PdfString("Adobe"u8.ToArray()))
                .Set("Ordering", new PdfString("Identity"u8.ToArray()))
                .Set("Supplement", 0))
            .Set("FontDescriptor", descriptor)
            .Set("DW", 1000)
            .Set("W", new PdfArray().Add(0).Add(widths));
        if (!Font.IsCff)
            cidFontDictionary.Set("CIDToGIDMap", "Identity"); // a CFF subset maps CIDs through its own charset
        var cidFont = file.Write(cidFontDictionary);

        var toUnicode = file.WriteStream(new PdfDictionary(), ToUnicodeCMap());

        file.Write(Reference, new PdfDictionary()
            .Set("Type", "Font")
            .Set("Subtype", "Type0")
            .Set("BaseFont", baseFont)
            .Set("Encoding", "Identity-H")
            .Set("DescendantFonts", new PdfArray().Add(cidFont))
            .Set("ToUnicode", toUnicode));
    }

    private byte[] ToUnicodeCMap()
    {
        var text = new StringBuilder(64 + _order.Count * 24);
        text.Append("/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n");
        text.Append("/CIDSystemInfo <</Registry (Adobe) /Ordering (UCS) /Supplement 0>> def\n");
        text.Append("/CMapName /Adobe-Identity-UCS def\n/CMapType 2 def\n");
        text.Append("1 begincodespacerange\n<0000> <FFFF>\nendcodespacerange\n");

        // bfchar in groups of at most 100, as the CMap syntax asks.
        var pending = new List<(int Id, int Codepoint)>(100);
        for (var id = 1; id < _codepoints.Count; id++)
        {
            if (_codepoints[id] < 0)
                continue;
            pending.Add((id, _codepoints[id]));
            if (pending.Count == 100)
                FlushBfChar(text, pending);
        }

        if (pending.Count > 0)
            FlushBfChar(text, pending);

        text.Append("endcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }

    private static void FlushBfChar(StringBuilder text, List<(int Id, int Codepoint)> pending)
    {
        text.Append(pending.Count).Append(" beginbfchar\n");
        foreach (var (id, codepoint) in pending)
        {
            text.Append('<').Append(id.ToString("X4")).Append("> <");
            if (codepoint <= 0xFFFF)
            {
                text.Append(codepoint.ToString("X4"));
            }
            else
            {
                // A supplementary code point is a surrogate pair in UTF-16BE.
                var pair = char.ConvertFromUtf32(codepoint);
                text.Append(((int)pair[0]).ToString("X4")).Append(((int)pair[1]).ToString("X4"));
            }

            text.Append(">\n");
        }

        text.Append("endbfchar\n");
        pending.Clear();
    }

    /// <summary>Six uppercase letters from the glyph set, so the same subset gets the same tag.</summary>
    private string SubsetTag()
    {
        uint hash = 2166136261;
        foreach (var glyph in _order)
            hash = (hash ^ glyph) * 16777619;
        Span<char> tag = stackalloc char[6];
        for (var i = 0; i < 6; i++)
        {
            tag[i] = (char)('A' + hash % 26);
            hash /= 26;
        }

        return new string(tag);
    }

    private static string SanitizeName(string name)
    {
        var builder = new StringBuilder(name.Length);
        foreach (var c in name)
        {
            if (c is > ' ' and < (char)0x7F && c is not ('/' or '#' or '(' or ')' or '<' or '>' or '[' or ']' or '{' or '}' or '%'))
                builder.Append(c);
        }

        return builder.Length > 0 ? builder.ToString() : "Font";
    }
}
