using Pragmatic.Pdf.Extraction;

namespace Pragmatic.Pdf.Rendering.Fonts;

/// <summary>
///     The character a glyph id names in a TrueType face a file uses without embedding it or mapping its codes to text, read
///     off the order the face numbers its glyphs in. Most faces number their first glyphs in the 258 standard Macintosh names;
///     the Windows core faces (Arial and Arial Narrow, Times New Roman, Courier New) leave out two of them, the no-break space
///     at 172 and the Apple logo at 210, so each glyph from there sits one place, then two, before its standard position.
///     Measured on the faces Windows ships; Arial Black keeps the standard order.
/// </summary>
internal static class UnembeddedGlyphOrder
{
    private const int NoBreakSpace = 172;
    private const int AppleLogo = 210;

    /// <summary>The text of <paramref name="glyph" /> in the face <paramref name="baseFont" /> names, or null where the order says nothing.</summary>
    public static string? Text(int glyph, string? baseFont)
    {
        var standard = !IsWindowsCore(baseFont) ? glyph
            : glyph < NoBreakSpace ? glyph
            : glyph < AppleLogo - 1 ? glyph + 1
            : glyph + 2;
        return standard >= 3 && TrueTypeGlyphNames.Standard(standard) is { } name ? GlyphNames.ToText(name) : null;
    }

    // The family a PostScript or Windows name gives, whatever the subset prefix, style suffix or separators: ABCDEF+Arial,Bold,
    // ArialMT, TimesNewRomanPS-BoldMT, Courier New.
    private static bool IsWindowsCore(string? baseFont)
    {
        if (baseFont is null)
            return false;
        var plus = baseFont.IndexOf('+', StringComparison.Ordinal);
        var family = new string(baseFont[(plus == 6 ? 7 : 0)..].Where(char.IsAsciiLetter).Select(char.ToLowerInvariant).ToArray());
        if (family.StartsWith("arialblack", StringComparison.Ordinal))
            return false;
        return family.StartsWith("arial", StringComparison.Ordinal) || family.StartsWith("timesnewroman", StringComparison.Ordinal)
               || family.StartsWith("couriernew", StringComparison.Ordinal);
    }
}
