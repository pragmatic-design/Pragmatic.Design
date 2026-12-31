namespace Pragmatic.Pdf.Extraction.Tables;

/// <summary>
///     Finds the standard font a <c>/BaseFont</c> names: one of the 14 by its own name, or by the names producers use for
///     the same faces (Arial for Helvetica, TimesNewRoman for Times, CourierNew for Courier, with <c>,Bold</c>,
///     <c>-BoldMT</c> and similar style suffixes), a subset tag (<c>ABCDEF+</c>) set aside.
/// </summary>
internal static class StandardFonts
{
    private static readonly Dictionary<string, StandardFontMetrics> ByName = Build();

    private static Dictionary<string, StandardFontMetrics> Build()
    {
        var map = new Dictionary<string, StandardFontMetrics>(StringComparer.OrdinalIgnoreCase);
        foreach (var font in StandardFontTable.Fonts)
            map[font.Name] = font;
        return map;
    }

    /// <summary>The metrics of the standard font <paramref name="baseFont" /> names, or null when it names none.</summary>
    public static StandardFontMetrics? Find(string? baseFont)
    {
        if (string.IsNullOrEmpty(baseFont))
            return null;
        var name = baseFont.Length > 7 && baseFont[6] == '+' ? baseFont[7..] : baseFont;
        if (ByName.TryGetValue(name, out var exact))
            return exact;

        var family = Family(name);
        if (family is null)
            return null;
        var lower = name.ToLowerInvariant();
        var bold = lower.Contains("bold", StringComparison.Ordinal) || lower.Contains("black", StringComparison.Ordinal) || lower.Contains("heavy", StringComparison.Ordinal);
        var slanted = lower.Contains("italic", StringComparison.Ordinal) || lower.Contains("oblique", StringComparison.Ordinal);
        var style = (family, bold, slanted) switch
        {
            ("Times", false, false) => "Times-Roman",
            ("Times", true, false) => "Times-Bold",
            ("Times", false, true) => "Times-Italic",
            ("Times", true, true) => "Times-BoldItalic",
            (_, false, false) => family,
            (_, true, false) => $"{family}-Bold",
            (_, false, true) => $"{family}-Oblique",
            _ => $"{family}-BoldOblique",
        };
        return ByName[style];
    }

    private static string? Family(string name)
    {
        if (name.StartsWith("Helvetica", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Arial", StringComparison.OrdinalIgnoreCase))
            return "Helvetica";
        if (name.StartsWith("Times", StringComparison.OrdinalIgnoreCase))
            return "Times";
        if (name.StartsWith("Courier", StringComparison.OrdinalIgnoreCase))
            return "Courier";
        return null;
    }
}
