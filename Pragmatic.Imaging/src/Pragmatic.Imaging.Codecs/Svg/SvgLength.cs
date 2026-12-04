namespace Pragmatic.Imaging.Codecs.Svg;

/// <summary>
///     A length as written: a number and its unit. Absolute units convert at 96 user units to the inch, as CSS does;
///     <c>em</c> is the font size, <c>ex</c> half of it, <c>rem</c> the root's, and a percentage is of a length the caller names.
/// </summary>
internal readonly record struct SvgLength(float Value, SvgUnit Unit)
{
    public static readonly SvgLength Zero = new(0, SvgUnit.None);

    /// <summary>The length in user units.</summary>
    /// <param name="fontSize">What <c>em</c> is.</param>
    /// <param name="percentOf">What 100% is.</param>
    /// <param name="rootFontSize">What <c>rem</c> is: the root element's font size.</param>
    public float Resolve(float fontSize, float percentOf, float rootFontSize = 16) => Unit switch
    {
        SvgUnit.Rem => Value * rootFontSize,
        SvgUnit.Q => Value * 96 / 101.6f,
        SvgUnit.None or SvgUnit.Px => Value,
        SvgUnit.Em => Value * fontSize,
        SvgUnit.Ex => Value * fontSize / 2,
        SvgUnit.Percent => Value * percentOf / 100,
        SvgUnit.In => Value * 96,
        SvgUnit.Cm => Value * 96 / 2.54f,
        SvgUnit.Mm => Value * 96 / 25.4f,
        SvgUnit.Pt => Value * 4 / 3,
        SvgUnit.Pc => Value * 16,
        _ => Value,
    };

    /// <summary>A length that is the whole value, white space around it allowed; null for anything else.</summary>
    public static SvgLength? Parse(string? text)
    {
        if (text is null)
            return null;
        var scanner = new SvgScanner(text);
        if (!TryRead(ref scanner, out var length))
            return null;
        scanner.SkipSpaces();
        return scanner.AtEnd ? length : null;
    }

    /// <summary>A length at the scanner's position: a number, then a unit if one is written right after it.</summary>
    public static bool TryRead(ref SvgScanner scanner, out SvgLength length)
    {
        length = Zero;
        if (!scanner.TryNumber(out var value))
            return false;
        var unit = ParseUnit(scanner.Word());
        if (unit is not { } known)
            return false;
        length = new SvgLength(value, known);
        return true;
    }

    /// <summary>A comma or space separated list of lengths, null when any item is not one.</summary>
    public static List<SvgLength>? ParseList(string? text)
    {
        if (text is null)
            return null;
        var list = new List<SvgLength>();
        var scanner = new SvgScanner(text);
        scanner.SkipSpaces();
        while (!scanner.AtEnd)
        {
            if (!TryRead(ref scanner, out var length))
                return null;
            list.Add(length);
            scanner.SkipSeparator();
        }

        return list;
    }

    private static SvgUnit? ParseUnit(ReadOnlySpan<char> word)
    {
        if (word.Length == 0)
            return SvgUnit.None;
        if (word.SequenceEqual("%"))
            return SvgUnit.Percent;
        Span<char> lower = stackalloc char[word.Length];
        word.ToLowerInvariant(lower);
        return lower switch
        {
            "px" => SvgUnit.Px,
            "em" => SvgUnit.Em,
            "ex" => SvgUnit.Ex,
            "in" => SvgUnit.In,
            "cm" => SvgUnit.Cm,
            "mm" => SvgUnit.Mm,
            "pt" => SvgUnit.Pt,
            "pc" => SvgUnit.Pc,
            "q" => SvgUnit.Q,
            "rem" => SvgUnit.Rem,
            _ => null,
        };
    }
}
