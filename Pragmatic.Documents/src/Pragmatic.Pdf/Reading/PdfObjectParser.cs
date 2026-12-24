using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Security;

namespace Pragmatic.Pdf.Reading;

/// <summary>
///     Builds objects from tokens (ISO 32000-1 §7.3): direct objects of every type, <c>n g R</c>
///     references by lookahead, indirect objects at an offset, and streams, whose length is taken from
///     the dictionary when it is right and found by searching for <c>endstream</c> when it is not.
/// </summary>
internal sealed class PdfObjectParser
{
    private readonly ReadOnlyMemory<byte> _data;
    private readonly PdfDocumentReader? _document;

    public PdfObjectParser(ReadOnlyMemory<byte> data, PdfDocumentReader? document)
    {
        _data = data;
        _document = document;
    }

    public ReadOnlyMemory<byte> Data => _data;

    /// <summary>Parses <c>n g obj … endobj</c> at <paramref name="offset" />; the number is checked against <paramref name="expected" /> when given.</summary>
    public (PdfReference Reference, PdfObject Value) ParseIndirect(int offset, int? expected = null)
    {
        var lexer = new PdfLexer(_data.Span, offset);
        var number = lexer.Next();
        var generation = lexer.Next();
        var obj = lexer.Next();
        if (number.Kind != PdfTokenKind.Number || generation.Kind != PdfTokenKind.Number || !lexer.KeywordIs(obj, "obj"u8))
            throw new PdfReadException($"No indirect object at offset {offset}.");
        var reference = new PdfReference((int)lexer.NumberValue(number), (int)lexer.NumberValue(generation));
        if (expected is { } n && reference.Number != n)
            throw new PdfReadException($"Object {n} expected at offset {offset}, found {reference.Number}.");

        var position = lexer.Position;
        var value = Parse(ref position, reference);
        return (reference, value);
    }

    /// <summary>
    ///     Parses one object at <paramref name="position" />, which moves past it. A dictionary followed by
    ///     <c>stream</c> becomes a <see cref="PdfStream" />, decrypted for <paramref name="owner" /> when the
    ///     file is encrypted. The <c>endobj</c> keyword, when present, is consumed.
    /// </summary>
    public PdfObject Parse(ref int position, PdfReference? owner = null)
    {
        var lexer = new PdfLexer(_data.Span, position);
        var value = ParseValue(ref lexer, owner, depth: 0);
        var after = lexer.Position;
        var next = lexer.Next();
        if (value is PdfDictionary dictionary && lexer.KeywordIs(next, "stream"u8))
        {
            value = ReadStream(dictionary, ref lexer, owner);
            after = lexer.Position;
            next = lexer.Next();
        }

        position = lexer.KeywordIs(next, "endobj"u8) ? lexer.Position : after;
        return value;
    }

    private PdfObject ParseValue(ref PdfLexer lexer, PdfReference? owner, int depth)
    {
        if (depth > 256)
            throw new PdfReadException("Objects nested deeper than 256 levels.");
        var token = lexer.Next();
        switch (token.Kind)
        {
            case PdfTokenKind.Number:
                return NumberOrReference(ref lexer, token);
            case PdfTokenKind.Name:
                return new PdfName(lexer.NameValue(token));
            case PdfTokenKind.LiteralString or PdfTokenKind.HexString:
                var bytes = lexer.StringValue(token);
                if (SecurityFor(owner) is { } security)
                    bytes = security.DecryptString(bytes, owner!.Value);
                return new PdfString(bytes);
            case PdfTokenKind.ArrayOpen:
                var array = new PdfArray();
                while (true)
                {
                    var peek = lexer;
                    var item = peek.Next();
                    if (item.Kind is PdfTokenKind.ArrayClose)
                    {
                        lexer = peek;
                        break;
                    }

                    if (item.Kind is PdfTokenKind.EndOfInput or PdfTokenKind.DictionaryClose)
                    {
                        lexer = peek;
                        break; // unterminated: what was read stands
                    }

                    if (item.Kind == PdfTokenKind.Keyword && (lexer.KeywordIs(item, "endobj"u8) || lexer.KeywordIs(item, "stream"u8) || lexer.KeywordIs(item, "endstream"u8)))
                        break;
                    array.Add(ParseValue(ref lexer, owner, depth + 1));
                }

                return array;
            case PdfTokenKind.DictionaryOpen:
                var dictionary = new PdfDictionary();
                PdfString? plainContents = null; // a signature's /Contents is the one string an encrypted file leaves plain (§7.6.2)
                while (true)
                {
                    var key = lexer.Next();
                    if (key.Kind is PdfTokenKind.DictionaryClose or PdfTokenKind.EndOfInput)
                        break;
                    if (key.Kind != PdfTokenKind.Name)
                    {
                        // Not a key: a stray value, or a keyword ending the object early.
                        if (key.Kind == PdfTokenKind.Keyword && (lexer.KeywordIs(key, "endobj"u8) || lexer.KeywordIs(key, "stream"u8)))
                        {
                            lexer.Position = key.Start;
                            break;
                        }

                        continue;
                    }

                    var name = lexer.NameValue(key);
                    var peek = lexer;
                    var valueToken = peek.Next();
                    if (valueToken.Kind is PdfTokenKind.DictionaryClose)
                    {
                        dictionary.Set(name, PdfNull.Instance); // a key with no value
                        lexer = peek;
                        break;
                    }

                    if (name == "Contents" && valueToken.Kind is PdfTokenKind.LiteralString or PdfTokenKind.HexString && SecurityFor(owner) is not null)
                        plainContents = new PdfString(peek.StringValue(valueToken));
                    dictionary.Set(name, ParseValue(ref lexer, owner, depth + 1));
                }

                if (plainContents is not null && dictionary["Type"] is PdfName { Value: "Sig" or "DocTimeStamp" })
                    dictionary.Set("Contents", plainContents);
                return dictionary;
            case PdfTokenKind.Keyword:
                if (lexer.KeywordIs(token, "true"u8))
                    return PdfBoolean.True;
                if (lexer.KeywordIs(token, "false"u8))
                    return PdfBoolean.False;
                if (lexer.KeywordIs(token, "null"u8))
                    return PdfNull.Instance;
                // An unknown keyword where a value should be: readers treat it as null and go on.
                return PdfNull.Instance;
            case PdfTokenKind.ArrayClose or PdfTokenKind.DictionaryClose or PdfTokenKind.BraceOpen or PdfTokenKind.BraceClose:
                return PdfNull.Instance;
            default:
                throw new PdfReadException($"Unexpected end of data at {lexer.Position}.");
        }
    }

    /// <summary><c>n g R</c> is a reference; otherwise the number alone, the lexer left after it.</summary>
    private static PdfObject NumberOrReference(ref PdfLexer lexer, PdfToken first)
    {
        if (lexer.IsInteger(first))
        {
            var peek = lexer;
            var second = peek.Next();
            if (second.Kind == PdfTokenKind.Number && peek.IsInteger(second))
            {
                var third = peek.Next();
                if (peek.KeywordIs(third, "R"u8))
                {
                    lexer = peek;
                    return new PdfIndirect(new PdfReference((int)lexer.NumberValue(first), (int)lexer.NumberValue(second)));
                }
            }
        }

        var value = lexer.NumberValue(first);
        return value == Math.Floor(value) && Math.Abs(value) < int.MaxValue ? PdfNumber.Of((int)value) : PdfNumber.Of(value);
    }

    /// <summary>The stream data after the <c>stream</c> keyword: by /Length when it lands on <c>endstream</c>, by search otherwise.</summary>
    private PdfStream ReadStream(PdfDictionary dictionary, ref PdfLexer lexer, PdfReference? owner)
    {
        var data = _data.Span;
        var start = lexer.Position;
        // The keyword is followed by CRLF or LF (a lone CR is tolerated, as readers do).
        if (start < data.Length && data[start] == (byte)'\r')
            start++;
        if (start < data.Length && data[start] == (byte)'\n')
            start++;

        var length = -1;
        var lengthValue = dictionary["Length"];
        if (lengthValue is PdfIndirect indirect && _document is not null)
            lengthValue = _document.GetObject(indirect.Reference);
        if (lengthValue is PdfNumber number && number.Value >= 0 && start + number.Value <= data.Length)
            length = (int)number.Value;

        var end = -1;
        if (length >= 0 && EndstreamFollows(data, start + length))
            end = start + length;
        if (end < 0)
        {
            // The length is wrong or missing: the data runs to the next "endstream", less its end-of-line.
            var index = data[start..].IndexOf("endstream"u8);
            if (index < 0)
                throw new PdfReadException($"A stream at offset {start} has no endstream.");
            end = start + index;
            if (end > start && data[end - 1] == (byte)'\n')
                end--;
            if (end > start && data[end - 1] == (byte)'\r')
                end--;
        }

        var raw = _data.Slice(start, end - start);
        if (SecurityFor(owner) is { } security && !IsExemptFromEncryption(dictionary))
            raw = security.DecryptStream(raw.Span, owner!.Value);

        // Past "endstream".
        var tail = data[end..].IndexOf("endstream"u8);
        lexer.Position = tail < 0 ? data.Length : end + tail + "endstream".Length;
        return new PdfStream(dictionary, raw, _document);
    }

    private static bool IsExemptFromEncryption(PdfDictionary dictionary) => dictionary["Type"] is PdfName { Value: "XRef" };

    /// <summary>The handler to decrypt <paramref name="owner" />'s strings and streams with: none for a direct object, an open file, or the /Encrypt dictionary itself.</summary>
    private StandardSecurityHandler? SecurityFor(PdfReference? owner)
    {
        if (owner is not { } reference || _document?.Security is not { } security)
            return null;
        return _document.EncryptReference is { } encrypt && encrypt.Number == reference.Number ? null : security;
    }

    private static bool EndstreamFollows(ReadOnlySpan<byte> data, int position)
    {
        var i = position;
        var skipped = 0;
        while (i < data.Length && PdfLexer.IsWhitespace(data[i]) && skipped < 4)
        {
            i++;
            skipped++;
        }

        return data[i..].StartsWith("endstream"u8);
    }
}
