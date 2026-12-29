using Pragmatic.Imaging.Codecs.Fonts;

namespace Pragmatic.Pdf.Rendering.Fonts;

/// <summary>
///     The faces a font the file does not embed is drawn with: Liberation Sans, Serif and Mono in four styles (SIL Open Font
///     License 1.1, see <c>THIRD-PARTY-NOTICES.md</c>), metric-compatible with Helvetica, Times and Courier, so the standard 14
///     fonts of ISO 32000-1 §9.6.2.2 keep their advances. Any other font is matched by its name, then by the flags of its
///     descriptor. Symbol and ZapfDingbats have no substitute here.
/// </summary>
/// <remarks>
///     A face is parsed once and shared by every render: only what a parsed <see cref="TrueTypeFont" /> reads without changing
///     (the Unicode cmap, the advances, the outlines) may be asked of it.
/// </remarks>
internal static class SubstituteFonts
{
    private const int FixedPitch = 1;
    private const int Serif = 2;
    private const int Italic = 64;
    private const int ForceBold = 1 << 18;

    private static readonly Lazy<TrueTypeFont>[] Faces =
    [
        Face("LiberationSans-Regular.ttf"), Face("LiberationSans-Bold.ttf"), Face("LiberationSans-Italic.ttf"), Face("LiberationSans-BoldItalic.ttf"),
        Face("LiberationSerif-Regular.ttf"), Face("LiberationSerif-Bold.ttf"), Face("LiberationSerif-Italic.ttf"), Face("LiberationSerif-BoldItalic.ttf"),
        Face("LiberationMono-Regular.ttf"), Face("LiberationMono-Bold.ttf"), Face("LiberationMono-Italic.ttf"), Face("LiberationMono-BoldItalic.ttf"),
    ];

    /// <summary>
    ///     The face for a font by its <c>BaseFont</c> and descriptor, or null for Symbol and ZapfDingbats, whose glyphs no
    ///     Liberation face has.
    /// </summary>
    public static TrueTypeFont? For(string? baseFont, int flags, double weight, double italicAngle)
    {
        var name = Normalised(baseFont);
        if (name is "symbol" or "symbolmt" || name.Contains("dingbats", StringComparison.Ordinal))
            return null;

        var family = FamilyOf(name, flags);
        var bold = weight >= 600 || (flags & ForceBold) != 0 || name.Contains("bold", StringComparison.Ordinal) || name.Contains("black", StringComparison.Ordinal)
                   || name.Contains("heavy", StringComparison.Ordinal) || name.Contains("demi", StringComparison.Ordinal);
        var italic = (flags & Italic) != 0 || italicAngle != 0 || name.Contains("italic", StringComparison.Ordinal) || name.Contains("oblique", StringComparison.Ordinal);
        return Faces[family * 4 + (bold ? 1 : 0) + (italic ? 2 : 0)].Value;
    }

    // 0 Sans, 1 Serif, 2 Mono: a family the name gives, else the descriptor's fixed-pitch and serif flags.
    private static int FamilyOf(string name, int flags)
    {
        if (name.Contains("courier", StringComparison.Ordinal) || name.Contains("mono", StringComparison.Ordinal) || name.Contains("consol", StringComparison.Ordinal))
            return 2;
        if (name.Contains("helvetica", StringComparison.Ordinal) || name.Contains("arial", StringComparison.Ordinal) || name.Contains("sans", StringComparison.Ordinal)
            || name.Contains("verdana", StringComparison.Ordinal) || name.Contains("tahoma", StringComparison.Ordinal) || name.Contains("calibri", StringComparison.Ordinal))
            return 0;
        if (name.Contains("times", StringComparison.Ordinal) || name.Contains("serif", StringComparison.Ordinal) || name.Contains("roman", StringComparison.Ordinal)
            || name.Contains("georgia", StringComparison.Ordinal) || name.Contains("cambria", StringComparison.Ordinal) || name.Contains("garamond", StringComparison.Ordinal))
            return 1;
        if ((flags & FixedPitch) != 0)
            return 2;
        return (flags & Serif) != 0 ? 1 : 0;
    }

    // Lower case without a subset tag (six capitals and a plus) or the separators producers put between family and style.
    private static string Normalised(string? baseFont)
    {
        if (string.IsNullOrEmpty(baseFont))
            return "";
        var name = baseFont.Length > 7 && baseFont[6] == '+' && baseFont[..6].All(char.IsAsciiLetterUpper) ? baseFont[7..] : baseFont;
        return new string([.. name.Where(char.IsAsciiLetterOrDigit).Select(char.ToLowerInvariant)]);
    }

    private static Lazy<TrueTypeFont> Face(string file) => new(() =>
    {
        using var stream = typeof(SubstituteFonts).Assembly.GetManifestResourceStream("Pragmatic.Pdf.Rendering.Fonts." + file)
                           ?? throw new InvalidOperationException($"The substitute font {file} is missing from the assembly.");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return TrueTypeFont.Parse(bytes);
    });
}
