using System.Globalization;

namespace Pragmatic.Pdf.Extraction.Tables;

/// <summary>
///     One standard font's metrics, from <see cref="StandardFontTable" />: what a file that names the font without
///     <c>/Widths</c> or a program is measured with. Values are in thousandths of an em; the glyph list is read on first use.
/// </summary>
internal sealed class StandardFontMetrics(string name, int ascender, int descender, int left, int bottom, int right, int top, bool fixedPitch, string glyphs)
{
    private Dictionary<string, int>? _widths;
    private string?[]? _encoding;

    public string Name { get; } = name;

    public int Ascender { get; } = ascender;

    public int Descender { get; } = descender;

    public PdfRectangle BoundingBox { get; } = new(left, bottom, right, top);

    public bool FixedPitch { get; } = fixedPitch;

    /// <summary>The advance of a glyph, in thousandths of an em, or null when the font has no glyph of that name.</summary>
    public int? WidthOf(string glyphName) => Widths().TryGetValue(glyphName, out var width) ? width : null;

    /// <summary>The font's built-in encoding, code to glyph name: Standard for the Latin fonts, its own for Symbol and ZapfDingbats.</summary>
    public string?[] BuiltInEncoding()
    {
        if (_encoding is null)
            Read();
        return _encoding!;
    }

    private Dictionary<string, int> Widths()
    {
        if (_widths is null)
            Read();
        return _widths!;
    }

    private void Read()
    {
        var widths = new Dictionary<string, int>(StringComparer.Ordinal);
        var encoding = new string?[256];
        var fields = glyphs.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i + 2 < fields.Length; i += 3)
        {
            var code = int.Parse(fields[i], CultureInfo.InvariantCulture);
            var glyph = fields[i + 1];
            widths[glyph] = int.Parse(fields[i + 2], CultureInfo.InvariantCulture);
            if (code is >= 0 and < 256)
                encoding[code] = glyph;
        }

        _encoding = encoding;
        _widths = widths;
    }
}
