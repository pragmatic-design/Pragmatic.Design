using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Rendering;

/// <summary>
///     An inline image in a content stream (ISO 32000-1 §8.9.7), read from after its <c>BI</c>: the dictionary up to
///     <c>ID</c>, its abbreviated keys spelled out, one whitespace, then the data. Unencoded data is as long as the samples
///     need; encoded data runs to an <c>EI</c> standing alone. The renderer draws what it reads; the image list reports it.
/// </summary>
internal static class InlineImageReader
{
    // The abbreviations an inline image's dictionary may use (Table 93), and the keys they stand for.
    private static readonly Dictionary<string, string> Keys = new(StringComparer.Ordinal)
    {
        ["BPC"] = "BitsPerComponent",
        ["CS"] = "ColorSpace",
        ["D"] = "Decode",
        ["DP"] = "DecodeParms",
        ["F"] = "Filter",
        ["H"] = "Height",
        ["IM"] = "ImageMask",
        ["I"] = "Interpolate",
        ["W"] = "Width",
    };

    /// <summary>
    ///     Reads the image whose <c>BI</c> ends at <paramref name="position" />; returns the position after its <c>EI</c>, and
    ///     the image as a stream over its data, or null when the content ends before the data starts.
    /// </summary>
    public static int Read(PdfDocumentReader reader, ReadOnlyMemory<byte> content, int position, PdfDictionary? resources, out PdfStream? image)
    {
        image = null;
        var data = content.Span;
        var parser = new PdfObjectParser(content, reader);
        var dictionary = new PdfDictionary();
        while (true)
        {
            var lexer = new PdfLexer(data, position);
            var token = lexer.Next();
            if (token.Kind == PdfTokenKind.EndOfInput)
                return data.Length;
            if (lexer.KeywordIs(token, "ID"u8))
            {
                position = lexer.Position + 1; // the single whitespace after ID
                break;
            }

            var key = parser.Parse(ref position);
            if (key is not PdfName name)
                continue;
            var value = parser.Parse(ref position);
            dictionary.Set(Keys.GetValueOrDefault(name.Value, name.Value), value);
        }

        if (position >= data.Length)
            return data.Length;
        var length = dictionary["Filter"] is null ? UnencodedLength(reader, dictionary, resources) : -1;
        int end;
        int after;
        if (length >= 0 && position + length <= data.Length)
        {
            end = position + length;
            after = AfterEndImage(data, end);
        }
        else
        {
            end = EndImage(data, position);
            after = Math.Min(end + 2, data.Length);
        }

        image = new PdfStream(dictionary, content[position..end], reader);
        return after;
    }

    // The bytes the samples of an unencoded inline image take; -1 when its space or size cannot say.
    private static int UnencodedLength(PdfDocumentReader reader, PdfDictionary dictionary, PdfDictionary? resources)
    {
        var width = dictionary["Width"] is PdfNumber w ? (long)w.Value : 0;
        var height = dictionary["Height"] is PdfNumber h ? (long)h.Value : 0;
        var mask = dictionary["ImageMask"] is PdfBoolean { Value: true };
        var bits = mask ? 1 : dictionary["BitsPerComponent"] is PdfNumber b ? (long)b.Value : 8;
        var components = mask ? 1 : RenderColourSpace.Resolve(reader, dictionary["ColorSpace"], resources)?.Components ?? 0;
        if (width <= 0 || height <= 0 || bits <= 0 || components <= 0)
            return -1;
        var length = (width * components * bits + 7) / 8 * height;
        return length <= int.MaxValue ? (int)length : -1;
    }

    // Past the whitespace after the data and the EI that should follow; where the data ended if it does not.
    private static int AfterEndImage(ReadOnlySpan<byte> data, int end)
    {
        var at = end;
        while (at < data.Length && PdfLexer.IsWhitespace(data[at]))
            at++;
        return at + 1 < data.Length && data[at] == (byte)'E' && data[at + 1] == (byte)'I' ? at + 2 : end;
    }

    // Where an EI standing alone starts: whitespace before it, whitespace, a delimiter or the end after it.
    private static int EndImage(ReadOnlySpan<byte> data, int from)
    {
        for (var at = Math.Max(from, 1); at + 1 < data.Length; at++)
        {
            if (data[at] == (byte)'E' && data[at + 1] == (byte)'I' && PdfLexer.IsWhitespace(data[at - 1])
                && (at + 2 >= data.Length || PdfLexer.IsWhitespace(data[at + 2]) || PdfLexer.IsDelimiter(data[at + 2])))
                return at;
        }

        return data.Length;
    }
}
