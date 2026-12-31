using System.Globalization;
using System.Text;

namespace Pragmatic.Pdf.Extraction.Tables;

/// <summary>
///     The Adobe Glyph List, and the ZapfDingbats list, as lookups from glyph name to text, read from
///     <see cref="GlyphListTable" /> on first use.
/// </summary>
internal static class AdobeGlyphList
{
    private static readonly Lazy<Dictionary<string, string>> Agl = new(() => Parse(GlyphListTable.Agl));
    private static readonly Lazy<Dictionary<string, string>> Dingbats = new(() => Parse(GlyphListTable.ZapfDingbats));

    /// <summary>The text of a glyph name of the Adobe Glyph List, or null when the list does not have it.</summary>
    public static string? ToText(string name) => Agl.Value.TryGetValue(name, out var text) ? text : null;

    /// <summary>The text of a glyph name of the ZapfDingbats font (<c>a1</c> to <c>a206</c>), or null.</summary>
    public static string? DingbatToText(string name) => Dingbats.Value.TryGetValue(name, out var text) ? text : null;

    private static Dictionary<string, string> Parse(string table)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        var fields = table.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var text = new StringBuilder(4);
        for (var i = 0; i + 1 < fields.Length; i += 2)
        {
            text.Clear();
            foreach (var code in fields[i + 1].Split('_'))
                text.Append(char.ConvertFromUtf32(int.Parse(code, NumberStyles.HexNumber, CultureInfo.InvariantCulture)));
            map.TryAdd(fields[i], text.ToString());
        }

        return map;
    }
}
