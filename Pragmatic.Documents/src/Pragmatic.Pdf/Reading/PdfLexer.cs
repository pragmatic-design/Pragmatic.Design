using System.Buffers.Text;
using System.Globalization;
using System.Text;
using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Reading;

/// <summary>
///     The lexical syntax of ISO 32000-1 §7.2: whitespace and comments skipped, numbers, names with
///     <c>#xx</c> escapes, literal strings with their escapes and balanced parentheses, hexadecimal
///     strings, the delimiters, and bare keywords. Works on a span at a position and never throws on
///     malformed input: what it cannot read becomes a keyword or the end, for the parser to deal with.
/// </summary>
internal ref struct PdfLexer
{
    private readonly ReadOnlySpan<byte> _data;

    public PdfLexer(ReadOnlySpan<byte> data, int position)
    {
        _data = data;
        Position = position;
    }

    public int Position { get; set; }

    public ReadOnlySpan<byte> Data => _data;

    public static bool IsWhitespace(byte b) => b is 0x20 or 0x0A or 0x0D or 0x09 or 0x0C or 0x00;

    public static bool IsDelimiter(byte b) => b is (byte)'(' or (byte)')' or (byte)'<' or (byte)'>' or (byte)'[' or (byte)']' or (byte)'{' or (byte)'}' or (byte)'/' or (byte)'%';

    public static bool IsRegular(byte b) => !IsWhitespace(b) && !IsDelimiter(b);

    public void SkipWhitespaceAndComments()
    {
        while (Position < _data.Length)
        {
            var b = _data[Position];
            if (IsWhitespace(b))
            {
                Position++;
            }
            else if (b == (byte)'%')
            {
                while (Position < _data.Length && _data[Position] is not ((byte)'\n' or (byte)'\r'))
                    Position++;
            }
            else
            {
                break;
            }
        }
    }

    public PdfToken Next()
    {
        SkipWhitespaceAndComments();
        if (Position >= _data.Length)
            return new PdfToken(PdfTokenKind.EndOfInput, _data.Length, 0);

        var start = Position;
        var b = _data[Position];
        switch (b)
        {
            case (byte)'[':
                Position++;
                return new PdfToken(PdfTokenKind.ArrayOpen, start, 1);
            case (byte)']':
                Position++;
                return new PdfToken(PdfTokenKind.ArrayClose, start, 1);
            case (byte)'{':
                Position++;
                return new PdfToken(PdfTokenKind.BraceOpen, start, 1);
            case (byte)'}':
                Position++;
                return new PdfToken(PdfTokenKind.BraceClose, start, 1);
            case (byte)'<':
                if (Position + 1 < _data.Length && _data[Position + 1] == (byte)'<')
                {
                    Position += 2;
                    return new PdfToken(PdfTokenKind.DictionaryOpen, start, 2);
                }

                return HexString(start);
            case (byte)'>':
                if (Position + 1 < _data.Length && _data[Position + 1] == (byte)'>')
                {
                    Position += 2;
                    return new PdfToken(PdfTokenKind.DictionaryClose, start, 2);
                }

                Position++; // a stray '>' is noise
                return Next();
            case (byte)'(':
                return LiteralString(start);
            case (byte)'/':
                Position++;
                while (Position < _data.Length && IsRegular(_data[Position]))
                    Position++;
                return new PdfToken(PdfTokenKind.Name, start, Position - start);
            case (byte)')':
                Position++; // unbalanced: noise
                return Next();
        }

        // A number or a keyword: a run of regular characters.
        while (Position < _data.Length && IsRegular(_data[Position]))
            Position++;
        var length = Position - start;
        return new PdfToken(LooksNumeric(_data.Slice(start, length)) ? PdfTokenKind.Number : PdfTokenKind.Keyword, start, length);
    }

    private static bool LooksNumeric(ReadOnlySpan<byte> text)
    {
        if (text.Length == 0)
            return false;
        var digits = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c is >= (byte)'0' and <= (byte)'9')
                digits++;
            else if (c is not ((byte)'+' or (byte)'-' or (byte)'.'))
                return false;
        }

        return digits > 0;
    }

    private PdfToken LiteralString(int start)
    {
        Position++; // '('
        var depth = 1;
        while (Position < _data.Length)
        {
            var b = _data[Position++];
            if (b == (byte)'\\')
            {
                Position++; // whatever follows is escaped
            }
            else if (b == (byte)'(')
            {
                depth++;
            }
            else if (b == (byte)')')
            {
                if (--depth == 0)
                    break;
            }
        }

        return new PdfToken(PdfTokenKind.LiteralString, start, Position - start);
    }

    private PdfToken HexString(int start)
    {
        Position++; // '<'
        while (Position < _data.Length && _data[Position] != (byte)'>')
            Position++;
        if (Position < _data.Length)
            Position++; // '>'
        return new PdfToken(PdfTokenKind.HexString, start, Position - start);
    }

    // Decoding

    public double NumberValue(PdfToken token)
    {
        var text = _data.Slice(token.Start, token.Length);
        if (Utf8Parser.TryParse(text, out long integer, out var consumed) && consumed == text.Length)
            return integer;
        if (Utf8Parser.TryParse(text, out double real, out consumed) && consumed == text.Length)
            return real;
        // PDF allows forms .NET's parser does not ("--5", "3.", ".5e"): take the digits that make sense.
        return LenientNumber(text);
    }

    private static double LenientNumber(ReadOnlySpan<byte> text)
    {
        var negative = false;
        var i = 0;
        while (i < text.Length && text[i] is (byte)'+' or (byte)'-')
            negative |= text[i++] == (byte)'-';
        double value = 0;
        while (i < text.Length && text[i] is >= (byte)'0' and <= (byte)'9')
            value = value * 10 + (text[i++] - (byte)'0');
        if (i < text.Length && text[i] == (byte)'.')
        {
            i++;
            var scale = 0.1;
            while (i < text.Length && text[i] is >= (byte)'0' and <= (byte)'9')
            {
                value += (text[i++] - (byte)'0') * scale;
                scale /= 10;
            }
        }

        return negative ? -value : value;
    }

    public bool IsInteger(PdfToken token)
    {
        var text = _data.Slice(token.Start, token.Length);
        return Utf8Parser.TryParse(text, out long _, out var consumed) && consumed == text.Length;
    }

    /// <summary>A name token as a name object: the shared instance when it is a name every file repeats (<see cref="PdfNames" />).</summary>
    public PdfName Name(PdfToken token)
    {
        var raw = _data.Slice(token.Start + 1, token.Length - 1);
        if (raw.IndexOf((byte)'#') < 0 && PdfNames.Find(raw) is { } known)
            return known;
        return PdfNames.Of(NameValue(token));
    }

    /// <summary>The name without its solidus, <c>#xx</c> escapes decoded, as UTF-8.</summary>
    public string NameValue(PdfToken token)
    {
        var raw = _data.Slice(token.Start + 1, token.Length - 1);
        if (raw.IndexOf((byte)'#') < 0)
            return Encoding.UTF8.GetString(raw);
        Span<byte> decoded = raw.Length <= 256 ? stackalloc byte[raw.Length] : new byte[raw.Length];
        var n = 0;
        for (var i = 0; i < raw.Length; i++)
        {
            if (raw[i] == (byte)'#' && i + 2 < raw.Length + 0 && i + 2 <= raw.Length - 1 && TryHex(raw[i + 1], out var high) && TryHex(raw[i + 2], out var low))
            {
                decoded[n++] = (byte)((high << 4) | low);
                i += 2;
            }
            else
            {
                decoded[n++] = raw[i];
            }
        }

        return Encoding.UTF8.GetString(decoded[..n]);
    }

    public bool KeywordIs(PdfToken token, ReadOnlySpan<byte> keyword) => token.Kind == PdfTokenKind.Keyword && _data.Slice(token.Start, token.Length).SequenceEqual(keyword);

    /// <summary>The bytes of a string token: escapes resolved for a literal, pairs of digits for a hexadecimal one.</summary>
    public byte[] StringValue(PdfToken token)
    {
        var raw = _data.Slice(token.Start, token.Length);
        Span<byte> result = raw.Length <= 256 ? stackalloc byte[raw.Length] : new byte[raw.Length];
        return result[..Decode(token.Kind, raw, result)].ToArray();
    }

    /// <summary>
    ///     Writes the bytes of a string token into <paramref name="destination" />, as <see cref="StringValue" /> gives them,
    ///     and returns how many: never more than the token is long.
    /// </summary>
    public static int Decode(PdfTokenKind kind, ReadOnlySpan<byte> raw, Span<byte> destination)
        => kind == PdfTokenKind.HexString ? DecodeHex(raw, destination) : DecodeLiteral(raw, destination);

    private static int DecodeHex(ReadOnlySpan<byte> raw, Span<byte> result)
    {
        var count = 0;
        var high = -1;
        for (var i = 1; i < raw.Length && raw[i] != (byte)'>'; i++)
        {
            if (!TryHex(raw[i], out var nibble))
                continue;
            if (high < 0)
            {
                high = nibble;
            }
            else
            {
                result[count++] = (byte)((high << 4) | nibble);
                high = -1;
            }
        }

        if (high >= 0)
            result[count++] = (byte)(high << 4); // an odd final digit counts as if followed by 0
        return count;
    }

    private static int DecodeLiteral(ReadOnlySpan<byte> raw, Span<byte> result)
    {
        var count = 0;
        var end = raw.Length - 1; // the closing ')' if present
        if (end < 1 || raw[end] != (byte)')')
            end = raw.Length;
        for (var i = 1; i < end; i++)
        {
            var b = raw[i];
            if (b != (byte)'\\')
            {
                if (b == (byte)'\r')
                {
                    // An end-of-line in a literal is one LF, whatever form it takes.
                    if (i + 1 < end && raw[i + 1] == (byte)'\n')
                        i++;
                    result[count++] = (byte)'\n';
                }
                else
                {
                    result[count++] = b;
                }

                continue;
            }

            if (++i >= end)
                break;
            b = raw[i];
            switch (b)
            {
                case (byte)'n': result[count++] = (byte)'\n'; break;
                case (byte)'r': result[count++] = (byte)'\r'; break;
                case (byte)'t': result[count++] = (byte)'\t'; break;
                case (byte)'b': result[count++] = 0x08; break;
                case (byte)'f': result[count++] = 0x0C; break;
                case (byte)'\r':
                    if (i + 1 < end && raw[i + 1] == (byte)'\n')
                        i++;
                    break; // a line continuation
                case (byte)'\n':
                    break;
                case >= (byte)'0' and <= (byte)'7':
                    var value = b - (byte)'0';
                    for (var d = 1; d < 3 && i + 1 < end && raw[i + 1] is >= (byte)'0' and <= (byte)'7'; d++)
                        value = value * 8 + (raw[++i] - (byte)'0');
                    result[count++] = (byte)value;
                    break;
                default:
                    result[count++] = b; // "\(" "\)" "\\" and any other: the character itself
                    break;
            }
        }

        return count;
    }

    public static bool TryHex(byte c, out int value)
    {
        switch (c)
        {
            case >= (byte)'0' and <= (byte)'9':
                value = c - (byte)'0';
                return true;
            case >= (byte)'a' and <= (byte)'f':
                value = c - (byte)'a' + 10;
                return true;
            case >= (byte)'A' and <= (byte)'F':
                value = c - (byte)'A' + 10;
                return true;
            default:
                value = 0;
                return false;
        }
    }

}
