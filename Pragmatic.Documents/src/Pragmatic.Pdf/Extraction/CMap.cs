using System.Text;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Extraction;

/// <summary>
///     A CMap (ISO 32000-1 §9.7.5, §9.10.3): the codespace ranges that say how many bytes a code takes, and what codes map
///     to, CIDs (an encoding CMap) or text (a ToUnicode CMap). Read from an embedded stream, or one of the predefined CMaps
///     of Table 118, which the assembly ships (<see cref="Predefined" />); an embedded one may build on a predefined one
///     through <c>usecmap</c>.
/// </summary>
internal sealed class CMap
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, CMap?> PredefinedMaps = new(StringComparer.Ordinal);

    private readonly List<(int Bytes, uint Low, uint High)> _codespaces = [];
    private readonly Dictionary<int, int> _cids = [];
    private readonly List<(int Low, int High, int Cid)> _cidRanges = [];
    private readonly Dictionary<int, string> _text = [];
    private readonly List<(int Low, int High, string Text)> _textRanges = [];
    private CMapRuns? _runs; // a predefined CMap's own mappings
    private CMap? _parent; // the CMap this one uses

    public static CMap Identity { get; } = CreateIdentity();

    public static CMap IdentityVertical { get; } = CreateIdentity(vertical: true);

    public bool Vertical { get; private set; }

    public bool HasText => _text.Count > 0 || _textRanges.Count > 0;

    private static CMap CreateIdentity(bool vertical = false)
    {
        var map = new CMap { Vertical = vertical };
        map._codespaces.Add((2, 0, 0xFFFF));
        map._cidRanges.Add((0, 0xFFFF, 0));
        return map;
    }

    /// <summary>
    ///     A predefined CMap by name (Identity-H and -V, and the CMaps of ISO 32000-1 Table 118), or null when the name is
    ///     not one of them. A code such a CMap does not map is CID 0, the notdef glyph.
    /// </summary>
    public static CMap? Predefined(string name) => name switch
    {
        "Identity-H" => Identity,
        "Identity-V" => IdentityVertical,
        _ => PredefinedMaps.GetOrAdd(name, LoadPredefined),
    };

    private static CMap? LoadPredefined(string name)
    {
        if (CMapRuns.Load(name) is not { } runs)
            return null;
        var map = new CMap { _runs = runs, Vertical = runs.Vertical };
        map._codespaces.AddRange(runs.Codespaces);
        if (runs.Uses is { } uses && uses != name)
            map._parent = Predefined(uses);
        if (map._codespaces.Count == 0 && map._parent is { } parent)
            map._codespaces.AddRange(parent._codespaces); // a -V CMap states only what it overrides
        return map;
    }

    /// <summary>Parses the CMap syntax: codespace ranges, cid and bf chars and ranges; anything else is skipped.</summary>
    public static CMap Parse(ReadOnlySpan<byte> data)
    {
        var map = new CMap();
        var parser = new PdfObjectParser(data.ToArray(), null);
        var operands = new List<PdfObject>(8);
        var position = 0;
        while (true)
        {
            var lexer = new PdfLexer(data, position);
            var token = lexer.Next();
            if (token.Kind == PdfTokenKind.EndOfInput)
                break;
            if (token.Kind == PdfTokenKind.Keyword)
            {
                position = lexer.Position;
                if (lexer.KeywordIs(token, "begincodespacerange"u8))
                    map.ReadCodespaces(parser, ref position, data);
                else if (lexer.KeywordIs(token, "begincidrange"u8))
                    map.ReadRanges(parser, ref position, data, cid: true);
                else if (lexer.KeywordIs(token, "begincidchar"u8))
                    map.ReadChars(parser, ref position, data, cid: true);
                else if (lexer.KeywordIs(token, "beginbfrange"u8))
                    map.ReadRanges(parser, ref position, data, cid: false);
                else if (lexer.KeywordIs(token, "beginbfchar"u8))
                    map.ReadChars(parser, ref position, data, cid: false);
                else if (lexer.KeywordIs(token, "endcmap"u8))
                    break;
                else if (lexer.KeywordIs(token, "def"u8) && operands.Count >= 2 && operands[^2] is PdfName { Value: "WMode" } && operands[^1] is PdfNumber mode)
                    map.Vertical = mode.Value == 1;
                else if (lexer.KeywordIs(token, "usecmap"u8) && operands.Count >= 1 && operands[^1] is PdfName used)
                    map._parent = Predefined(used.Value);
                operands.Clear();
                continue;
            }

            operands.Add(parser.Parse(ref position));
            if (operands.Count > 16)
                operands.RemoveAt(0);
        }

        if (map._codespaces.Count == 0 && map._parent is { } parent)
            map._codespaces.AddRange(parent._codespaces);
        if (map._codespaces.Count == 0)
            map._codespaces.Add((map.LongestCode() > 0xFF ? 2 : 1, 0, map.LongestCode() > 0xFF ? 0xFFFFu : 0xFFu));
        return map;
    }

    private int LongestCode()
    {
        var longest = 0;
        foreach (var code in _cids.Keys)
            longest = Math.Max(longest, code);
        foreach (var code in _text.Keys)
            longest = Math.Max(longest, code);
        foreach (var (_, high, _) in _cidRanges)
            longest = Math.Max(longest, high);
        foreach (var (_, high, _) in _textRanges)
            longest = Math.Max(longest, high);
        return longest;
    }

    private void ReadCodespaces(PdfObjectParser parser, ref int position, ReadOnlySpan<byte> data)
    {
        while (TryReadString(parser, ref position, data, out var low))
        {
            if (!TryReadString(parser, ref position, data, out var high))
                break;
            var bytes = Math.Clamp(low.Length, 1, 4);
            _codespaces.Add((bytes, ToCode(low), ToCode(high)));
        }
    }

    private void ReadChars(PdfObjectParser parser, ref int position, ReadOnlySpan<byte> data, bool cid)
    {
        while (TryReadString(parser, ref position, data, out var source))
        {
            var destination = parser.Parse(ref position);
            if (cid)
            {
                if (destination is PdfNumber number)
                    _cids[(int)ToCode(source)] = (int)number.Value;
            }
            else if (destination is PdfString text)
            {
                _text[(int)ToCode(source)] = Utf16(text.Bytes.Span);
            }
            else if (destination is PdfName name)
            {
                _text[(int)ToCode(source)] = GlyphNames.ToText(name.Value) ?? "";
            }
        }
    }

    private void ReadRanges(PdfObjectParser parser, ref int position, ReadOnlySpan<byte> data, bool cid)
    {
        while (TryReadString(parser, ref position, data, out var lowBytes))
        {
            if (!TryReadString(parser, ref position, data, out var highBytes))
                break;
            var low = (int)ToCode(lowBytes);
            var high = (int)ToCode(highBytes);
            if (high < low)
                (low, high) = (high, low);
            var destination = parser.Parse(ref position);
            if (cid)
            {
                if (destination is PdfNumber number)
                    _cidRanges.Add((low, high, (int)number.Value));
            }
            else if (destination is PdfString text)
            {
                _textRanges.Add((low, high, Utf16(text.Bytes.Span)));
            }
            else if (destination is PdfArray array)
            {
                for (var i = 0; i < array.Count && low + i <= high; i++)
                {
                    if (array[i] is PdfString item)
                        _text[low + i] = Utf16(item.Bytes.Span);
                }
            }
        }
    }

    /// <summary>The next operand when it is a string; false at the closing keyword (or anything else).</summary>
    private static bool TryReadString(PdfObjectParser parser, ref int position, ReadOnlySpan<byte> data, out byte[] value)
    {
        var lexer = new PdfLexer(data, position);
        var token = lexer.Next();
        if (token.Kind is not (PdfTokenKind.HexString or PdfTokenKind.LiteralString))
        {
            if (token.Kind == PdfTokenKind.Keyword)
                position = lexer.Position; // the "end…" keyword is consumed
            value = [];
            return false;
        }

        value = ((PdfString)parser.Parse(ref position)).Bytes.ToArray();
        return true;
    }

    private static uint ToCode(ReadOnlySpan<byte> bytes)
    {
        uint code = 0;
        foreach (var b in bytes[..Math.Min(bytes.Length, 4)])
            code = (code << 8) | b;
        return code;
    }

    private static string Utf16(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length == 1)
            return ((char)bytes[0]).ToString();
        if (bytes.Length % 2 != 0)
            bytes = bytes[..^1];
        return Encoding.BigEndianUnicode.GetString(bytes);
    }

    /// <summary>Reads the next code off <paramref name="bytes" /> by the codespace ranges; returns how many bytes it took.</summary>
    public int NextCode(ReadOnlySpan<byte> bytes, out int code)
    {
        uint value = 0;
        var shortest = 4;
        for (var length = 1; length <= Math.Min(4, bytes.Length); length++)
        {
            value = (value << 8) | bytes[length - 1];
            foreach (var (count, low, high) in _codespaces)
            {
                shortest = Math.Min(shortest, count);
                if (count == length && value >= low && value <= high)
                {
                    code = (int)value;
                    return length;
                }
            }
        }

        // No range matched: the shortest codespace length, as readers do with a partial match.
        var taken = Math.Min(shortest, bytes.Length);
        code = (int)ToCode(bytes[..taken]);
        return Math.Max(taken, 1);
    }

    /// <summary>
    ///     The CID a code maps to; when the CMap says nothing, what the CMap it uses says, then CID 0 for a predefined CMap
    ///     and the code itself (identity) for an embedded one.
    /// </summary>
    public int ToCid(int code) => Lookup(code) ?? (_runs is null && _parent is null ? code : 0);

    private int? Lookup(int code)
    {
        if (_cids.TryGetValue(code, out var cid))
            return cid;
        foreach (var (low, high, start) in _cidRanges)
        {
            if (code >= low && code <= high)
                return start + (code - low);
        }

        if (_runs?.Find(code) is >= 0 and var found)
            return found;
        return _parent?.Lookup(code);
    }

    /// <summary>The text a code maps to, or null when the CMap has none for it.</summary>
    public string? ToText(int code)
    {
        if (_text.TryGetValue(code, out var text))
            return text;
        foreach (var (low, high, start) in _textRanges)
        {
            if (code >= low && code <= high)
            {
                // The range's text with its last UTF-16 unit advanced by the offset.
                if (start.Length == 0)
                    return "";
                var units = start.ToCharArray();
                units[^1] = (char)(units[^1] + (code - low));
                return new string(units);
            }
        }

        return null;
    }
}
