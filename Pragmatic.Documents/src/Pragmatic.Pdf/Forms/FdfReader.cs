using System.Text;
using System.Text.RegularExpressions;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Forms;

/// <summary>
///     The field values of an FDF file (ISO 32000-1 §12.7.8.3): the objects found by their <c>n g obj</c> headers, the
///     trailer's <c>/Root</c>, its <c>/FDF /Fields</c>, each field's <c>/T</c> joined to its parents' with dots and its
///     <c>/V</c> as text: a string decoded, a name's text for a button's state, the first of several choices. A field with no
///     <c>/V</c> and no kids is read as empty. Annotations, scripts and the rest of the file are not read.
/// </summary>
internal static partial class FdfReader
{
    private const int MaxDepth = 32;

    /// <summary>The values by full name; null when the data is not an FDF file this library can read.</summary>
    public static Dictionary<string, string?>? Read(byte[] data)
    {
        var parser = new PdfObjectParser(data, null);
        var latin = Encoding.Latin1.GetString(data);
        var offsets = new Dictionary<int, int>();
        foreach (Match match in ObjectHeader().Matches(latin))
            offsets[int.Parse(match.Groups[1].ValueSpan, System.Globalization.CultureInfo.InvariantCulture)] = match.Index;
        var trailer = latin.LastIndexOf("trailer", StringComparison.Ordinal);
        if (trailer < 0)
            return null;

        try
        {
            var position = trailer + "trailer".Length;
            var resolve = (PdfObject? value) => value is PdfIndirect indirect && offsets.TryGetValue(indirect.Reference.Number, out var at)
                ? parser.ParseIndirect(at, indirect.Reference.Number).Value
                : value;
            if (parser.Parse(ref position) is not PdfDictionary trailerDictionary
                || resolve(trailerDictionary["Root"]) is not PdfDictionary root
                || resolve(root["FDF"]) is not PdfDictionary fdf
                || resolve(fdf["Fields"]) is not PdfArray fields)
                return null;
            var values = new Dictionary<string, string?>(StringComparer.Ordinal);
            for (var i = 0; i < fields.Count; i++)
            {
                if (!Field(resolve, fields[i], "", values, 0))
                    return null;
            }

            return values;
        }
        catch (PdfReadException)
        {
            return null;
        }
    }

    private static bool Field(Func<PdfObject?, PdfObject?> resolve, PdfObject entry, string prefix, Dictionary<string, string?> values, int depth)
    {
        if (depth > MaxDepth || resolve(entry) is not PdfDictionary field || resolve(field["T"]) is not PdfString t)
            return false;
        var name = PdfTextString.Decode(t.Bytes.Span);
        var full = prefix.Length == 0 ? name : prefix + "." + name;
        var kids = resolve(field["Kids"]) as PdfArray;
        for (var i = 0; kids is not null && i < kids.Count; i++)
        {
            if (!Field(resolve, kids[i], full, values, depth + 1))
                return false;
        }

        var value = resolve(field["V"]);
        if (value is null && kids is { Count: > 0 })
            return true;
        values[full] = value switch
        {
            PdfString s => PdfTextString.Decode(s.Bytes.Span),
            PdfName n => n.Value,
            PdfArray { Count: > 0 } a when resolve(a[0]) is PdfString first => PdfTextString.Decode(first.Bytes.Span),
            _ => null,
        };
        return true;
    }

    [GeneratedRegex(@"(?<![0-9])([0-9]{1,9})\s+[0-9]{1,5}\s+obj\b")]
    private static partial Regex ObjectHeader();
}
