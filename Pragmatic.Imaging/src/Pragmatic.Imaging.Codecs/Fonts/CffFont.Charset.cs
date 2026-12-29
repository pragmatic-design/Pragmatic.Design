using System.Numerics;
using System.Text;
using static Pragmatic.Imaging.Codecs.Fonts.BigEndian;

namespace Pragmatic.Imaging.Codecs.Fonts;

// What a renderer needs to find a glyph in a bare CFF program (TN #5176 §13, §12): the charset, which names each glyph (or
// gives its CID, in a CID-keyed font), the built-in encoding from codes to glyphs, and the font matrix.
internal sealed partial class CffFont
{
    // StandardEncoding's codes 161 and up that are defined, in order: they name string ids 96 to 149 (TN #5176 Appendix B).
    private static readonly byte[] StandardHighCodes =
    [
        161, 162, 163, 164, 165, 166, 167, 168, 169, 170, 171, 172, 173, 174, 175, 177, 178, 179, 180, 182, 183, 184, 185, 186, 187,
        188, 189, 191, 193, 194, 195, 196, 197, 198, 199, 200, 202, 203, 205, 206, 207, 208, 225, 227, 232, 233, 234, 235, 241, 245,
        248, 249, 250, 251,
    ];

    private ushort[]? _charset; // glyph → string id, or CID in a CID-keyed font
    private Dictionary<string, ushort>? _glyphsByName;
    private Dictionary<int, ushort>? _glyphsByCid;

    /// <summary>The name StandardEncoding gives a code, or null where it defines none.</summary>
    public static string? StandardEncodingName(int code)
    {
        if (code is >= 32 and <= 126)
            return CffStandardStrings.Names[code - 31];
        var index = Array.IndexOf(StandardHighCodes, (byte)code);
        return code is > 0 and <= 255 && index >= 0 ? CffStandardStrings.Names[96 + index] : null;
    }

    /// <summary>The name of a glyph, from the charset; null in a CID-keyed font, whose glyphs have CIDs instead.</summary>
    public string? GlyphName(ushort glyph)
    {
        if (IsCidKeyed || glyph >= GlyphCount)
            return null;
        return StringOf(Charset()[glyph]);
    }

    /// <summary>The glyph a name stands for, or 0 (<c>.notdef</c>) when the charset has no such name.</summary>
    public ushort GlyphByName(string name)
    {
        if (_glyphsByName is null)
        {
            var map = new Dictionary<string, ushort>(GlyphCount, StringComparer.Ordinal);
            for (var g = (ushort)0; g < GlyphCount && !IsCidKeyed; g++)
            {
                if (StringOf(Charset()[g]) is { } glyphName)
                    map.TryAdd(glyphName, g);
            }

            _glyphsByName = map;
        }

        return _glyphsByName.TryGetValue(name, out var found) ? found : (ushort)0;
    }

    /// <summary>The glyph of a CID in a CID-keyed font; in any other the CID is the glyph id. 0 when the font has no such CID.</summary>
    public ushort GlyphByCid(int cid)
    {
        if (!IsCidKeyed)
            return cid > 0 && cid < GlyphCount ? (ushort)cid : (ushort)0;
        if (_glyphsByCid is null)
        {
            var charset = Charset();
            var map = new Dictionary<int, ushort>(GlyphCount);
            for (var g = (ushort)0; g < GlyphCount; g++)
                map.TryAdd(charset[g], g);
            _glyphsByCid = map;
        }

        return _glyphsByCid.TryGetValue(cid, out var found) ? found : (ushort)0;
    }

    /// <summary>
    ///     The program's own encoding, code to glyph name: StandardEncoding when the Top DICT names none or names it, or the
    ///     custom table with its supplements. ExpertEncoding is not carried, and reads as no names.
    /// </summary>
    public string?[] BuiltInEncoding()
    {
        var names = new string?[256];
        var offset = (int)(Operand(_topDict, 16) ?? 0);
        if (offset == 0)
        {
            for (var code = 0; code < 256; code++)
                names[code] = StandardEncodingName(code);
            return names;
        }

        var span = _data.Span;
        if (offset == 1 || IsCidKeyed || offset >= span.Length)
            return names;
        var format = span[offset];
        var at = offset + 1;
        var glyph = 1;
        switch (format & 0x7F)
        {
            case 0:
                for (int count = span[at++], i = 0; i < count && at < span.Length; i++, glyph++)
                    names[span[at++]] = GlyphName((ushort)glyph);
                break;
            case 1:
                for (int ranges = span[at++], r = 0; r < ranges && at + 1 < span.Length; r++, at += 2)
                {
                    for (int code = span[at], last = span[at] + span[at + 1]; code <= last && code < 256; code++, glyph++)
                        names[code] = GlyphName((ushort)glyph);
                }

                break;
            default:
                return names;
        }

        if ((format & 0x80) != 0 && at < span.Length)
        {
            for (int supplements = span[at++], s = 0; s < supplements && at + 2 < span.Length; s++, at += 3)
                names[span[at]] = StringOf(U16(span, at + 1));
        }

        return names;
    }

    /// <summary>
    ///     The matrix from glyph units to text space: the Top DICT's FontMatrix, 1/1000 when it gives none, and in a CID-keyed
    ///     font the matrix of the glyph's font dictionary before it.
    /// </summary>
    public Matrix3x2 FontMatrixOf(ushort glyph)
    {
        var top = MatrixIn(_topDict) ?? new Matrix3x2(0.001f, 0, 0, 0.001f, 0, 0);
        if (!IsCidKeyed || glyph >= GlyphCount || _fdSelect[glyph] >= _fontDicts.Length || MatrixIn(_fontDicts[_fdSelect[glyph]]) is not { } local)
            return top;
        return local * (MatrixIn(_topDict) ?? Matrix3x2.Identity);
    }

    private static Matrix3x2? MatrixIn(List<(int Op, byte[] Operands)> dict)
    {
        foreach (var (op, operands) in dict)
        {
            if (op != 0x0C07)
                continue;
            var v = DecodeOperands(operands);
            return v.Count == 6 ? new Matrix3x2((float)v[0], (float)v[1], (float)v[2], (float)v[3], (float)v[4], (float)v[5]) : null;
        }

        return null;
    }

    private string? StringOf(int sid)
    {
        if (sid < CffStandardStrings.Count)
            return CffStandardStrings.Names[sid];
        var index = sid - CffStandardStrings.Count;
        if (index >= _strings.Count)
            return null;
        var (start, end) = _strings[index];
        return Encoding.Latin1.GetString(_data.Span[start..end]);
    }

    // Formats 0, 1 and 2 of the charset; the predefined ISOAdobe one maps glyph i to string i, and the two expert ones,
    // which this reader does not carry, leave every glyph unnamed.
    private ushort[] Charset()
    {
        if (_charset is not null)
            return _charset;
        var charset = new ushort[GlyphCount];
        var offset = (int)(Operand(_topDict, 15) ?? 0);
        var span = _data.Span;
        if (offset == 0)
        {
            for (var g = 0; g < GlyphCount; g++)
                charset[g] = (ushort)g;
        }
        else if (offset > 2 && offset < span.Length)
        {
            var format = span[offset];
            var at = offset + 1;
            var glyph = 1;
            while (glyph < GlyphCount && at + 1 < span.Length)
            {
                if (format == 0)
                {
                    charset[glyph++] = U16(span, at);
                    at += 2;
                    continue;
                }

                if (format is not (1 or 2))
                    break;
                int first = U16(span, at);
                var left = format == 1 ? (at + 2 < span.Length ? span[at + 2] : 0) : (at + 3 < span.Length ? U16(span, at + 2) : 0);
                at += format == 1 ? 3 : 4;
                for (var k = 0; k <= left && glyph < GlyphCount; k++)
                    charset[glyph++] = (ushort)(first + k);
            }
        }

        return _charset = charset;
    }
}
