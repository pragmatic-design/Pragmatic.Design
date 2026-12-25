using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Reading;

/// <summary>
///     Arrays and dictionaries, built at their exact size: the items are gathered on a stack the thread keeps, and
///     the container gets one allocation of the right length instead of a list doubling as it fills. A file holds
///     thousands of them, and the doubling was most of what reading one allocated.
/// </summary>
internal sealed partial class PdfObjectParser
{
    [ThreadStatic] private static List<PdfObject>? _items;
    [ThreadStatic] private static List<KeyValuePair<PdfName, PdfObject>>? _entries;

    private PdfArray ParseArray(ref PdfLexer lexer, PdfReference? owner, int depth)
    {
        var items = _items ??= new List<PdfObject>(64);
        var start = items.Count;
        try
        {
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
                items.Add(ParseValue(ref lexer, owner, depth + 1));
            }

            var array = new PdfArray(items.Count - start);
            for (var i = start; i < items.Count; i++)
                array.Add(items[i]);
            return array;
        }
        finally
        {
            items.RemoveRange(start, items.Count - start);
        }
    }

    private PdfDictionary ParseDictionary(ref PdfLexer lexer, PdfReference? owner, int depth)
    {
        var entries = _entries ??= new List<KeyValuePair<PdfName, PdfObject>>(64);
        var start = entries.Count;
        try
        {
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

                var name = lexer.Name(key);
                var peek = lexer;
                var valueToken = peek.Next();
                if (valueToken.Kind is PdfTokenKind.DictionaryClose)
                {
                    Put(entries, start, name, PdfNull.Instance); // a key with no value
                    lexer = peek;
                    break;
                }

                if (name.Value == "Contents" && valueToken.Kind is PdfTokenKind.LiteralString or PdfTokenKind.HexString && SecurityFor(owner) is not null)
                    plainContents = new PdfString(peek.StringValue(valueToken));
                Put(entries, start, name, ParseValue(ref lexer, owner, depth + 1));
            }

            var dictionary = new PdfDictionary(entries.Count - start);
            for (var i = start; i < entries.Count; i++)
                dictionary.Append(entries[i].Key, entries[i].Value);
            if (plainContents is not null && dictionary["Type"] is PdfName { Value: "Sig" or "DocTimeStamp" })
                dictionary.Set("Contents", plainContents);
            return dictionary;
        }
        finally
        {
            entries.RemoveRange(start, entries.Count - start);
        }
    }

    /// <summary>A key set twice keeps its first place and its last value, as <see cref="PdfDictionary.Set(PdfName, PdfObject)" /> does.</summary>
    private static void Put(List<KeyValuePair<PdfName, PdfObject>> entries, int start, PdfName key, PdfObject value)
    {
        for (var i = start; i < entries.Count; i++)
        {
            if (string.Equals(entries[i].Key.Value, key.Value, StringComparison.Ordinal))
            {
                entries[i] = new KeyValuePair<PdfName, PdfObject>(entries[i].Key, value);
                return;
            }
        }

        entries.Add(new KeyValuePair<PdfName, PdfObject>(key, value));
    }
}
