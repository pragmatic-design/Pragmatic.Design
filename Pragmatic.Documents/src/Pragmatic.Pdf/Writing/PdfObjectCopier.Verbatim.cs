using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Writing;

/// <summary>
///     Objects held as the bytes of their source, not parsed: a scan of the value finds where it ends and every
///     reference in it, and <see cref="PdfVerbatimObject" /> writes the bytes with the references renumbered. Anything
///     the scan is not sure of goes through the object model instead: a stream (its length is rewritten), an encrypted
///     source, a value cut short or carrying a keyword where a value belongs.
/// </summary>
internal sealed partial class PdfObjectCopier
{
    private const int MaximumDepth = 256;

    private readonly List<PdfReference> _found = [];

    /// <summary>The object as its source's bytes, every reference in it mapped (and queued); null to parse it instead.</summary>
    private PdfVerbatimObject? HoldVerbatim(PdfDocumentReader source, int number)
    {
        if (_target.IsEncrypted || !source.TryLocate(number, out var data, out var position))
            return null;
        if (!TryScan(data.Span, position, out var start, out var end))
            return null;

        foreach (var reference in _found)
            Reference(source, reference);
        return new PdfVerbatimObject(this, source, data, start, end);
    }

    /// <summary>
    ///     Finds the extent of the value at <paramref name="position" /> and gathers its references into
    ///     <see cref="_found" />. False for anything a byte copy could get wrong.
    /// </summary>
    private bool TryScan(ReadOnlySpan<byte> data, int position, out int start, out int end)
    {
        _found.Clear();
        start = end = 0;
        var lexer = new PdfLexer(data, position);
        var depth = 0;
        var first = true;
        while (true)
        {
            var token = lexer.Next();
            if (first)
            {
                start = token.Start;
                first = false;
            }

            switch (token.Kind)
            {
                case PdfTokenKind.ArrayOpen or PdfTokenKind.DictionaryOpen:
                    if (++depth > MaximumDepth)
                        return false;
                    break;
                case PdfTokenKind.ArrayClose or PdfTokenKind.DictionaryClose:
                    if (--depth < 0)
                        return false;
                    break;
                case PdfTokenKind.Number:
                    if (lexer.IsInteger(token))
                    {
                        var peek = lexer;
                        var generation = peek.Next();
                        if (generation.Kind == PdfTokenKind.Number && peek.IsInteger(generation))
                        {
                            var keyword = peek.Next();
                            if (peek.KeywordIs(keyword, "R"u8))
                            {
                                _found.Add(new PdfReference((int)lexer.NumberValue(token), (int)lexer.NumberValue(generation)));
                                lexer = peek;
                            }
                        }
                    }

                    break;
                case PdfTokenKind.Name or PdfTokenKind.LiteralString or PdfTokenKind.HexString:
                    break;
                case PdfTokenKind.Keyword:
                    // true, false and null are values; any other keyword here (endobj before the value closed, a
                    // stray word the parser would read as null) is something a byte copy would carry over wrong.
                    if (!lexer.KeywordIs(token, "true"u8) && !lexer.KeywordIs(token, "false"u8) && !lexer.KeywordIs(token, "null"u8))
                        return false;
                    break;
                default:
                    return false; // the end of the data, braces
            }

            if (depth > 0)
                continue;
            end = lexer.Position;
            // A dictionary followed by "stream" is a stream: its length is rewritten, so it is parsed.
            var after = lexer;
            return !after.KeywordIs(after.Next(), "stream"u8);
        }
    }
}
