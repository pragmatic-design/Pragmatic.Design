using System.Globalization;
using System.Text;

namespace Pragmatic.Pdf.Forms;

/// <summary>
///     What a formatted field shows for the value it holds, the way Acrobat's <c>AFNumber_Format</c>, <c>AFPercent_Format</c>
///     and <c>AFDate_FormatEx</c> show it, and the reading of a value as the number or date the format needs. A number is held
///     with a dot for its decimals, or a comma when the format writes one, and no thousands separator; a date in ISO 8601 or in
///     the format's own pattern. Rounding is half away from zero; month and day names are English, as Acrobat writes them.
/// </summary>
internal static class FieldFormatter
{
    private static readonly string[] IsoDates = ["yyyy-MM-dd", "yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss"];

    private static readonly NumberFormatInfo CommaDecimal = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = "" };

    /// <summary>The text the format shows for <paramref name="value" />, and whether it is shown in red; false when the format cannot read it.</summary>
    public static bool TryShow(PdfFieldFormat format, string value, out string shown, out bool red)
    {
        shown = value;
        red = false;
        switch (format.Kind)
        {
            case PdfFieldFormatKind.Date:
                if (DotNetPattern(format.DatePattern) is not { } pattern || !TryDate(pattern, value, out var date))
                    return false;
                shown = date.ToString(pattern, CultureInfo.InvariantCulture);
                return true;
            case PdfFieldFormatKind.Percent:
                if (!TryNumber(format, value, out var fraction))
                    return false;
                var percent = Digits(fraction * 100, format);
                shown = (fraction < 0 && percent.Any(static c => c is >= '1' and <= '9') ? "-" : "") + (format.PercentFirst ? "%" + percent : percent + "%");
                return true;
            default:
                if (!TryNumber(format, value, out var number))
                    return false;
                var digits = Digits(number, format);
                var body = format.CurrencyFirst ? format.Currency + digits : digits + format.Currency;
                if (number >= 0 || !digits.Any(static c => c is >= '1' and <= '9'))
                {
                    shown = body;
                    return true;
                }

                (shown, red) = format.Negative switch
                {
                    PdfNegativeStyle.Red => (body, true),
                    PdfNegativeStyle.Parentheses => ("(" + body + ")", false),
                    PdfNegativeStyle.RedParentheses => ("(" + body + ")", true),
                    _ => ("-" + body, false),
                };
                return true;
        }
    }

    /// <summary>
    ///     The number a value holds: a dot for the decimals, or a comma when <paramref name="format" /> writes one; no thousands
    ///     separator; at most 15 digits before the decimals, what a double holds exactly.
    /// </summary>
    public static bool TryNumber(PdfFieldFormat? format, string value, out double number)
    {
        const NumberStyles style = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite;
        var comma = format?.Separators is PdfNumberSeparators.DotAndComma or PdfNumberSeparators.Comma && value.Contains(',', StringComparison.Ordinal);
        return double.TryParse(value, style, comma ? CommaDecimal : CultureInfo.InvariantCulture, out number) && Math.Abs(number) < 1e15;
    }

    /// <summary>The .NET custom format an Acrobat date pattern is; null for a pattern with a letter run this library does not know.</summary>
    public static string? DotNetPattern(string? pattern)
    {
        if (string.IsNullOrEmpty(pattern))
            return null;
        var result = new StringBuilder();
        var specifiers = 0;
        for (var i = 0; i < pattern.Length;)
        {
            var c = pattern[i];
            if (c == '\\' && i + 1 < pattern.Length)
            {
                Literal(result, pattern[i + 1]);
                i += 2;
                continue;
            }

            if (c is not ('d' or 'm' or 'y' or 'H' or 'h' or 'M' or 's' or 't'))
            {
                Literal(result, c);
                i++;
                continue;
            }

            var run = 1;
            while (i + run < pattern.Length && pattern[i + run] == c)
                run++;
            var mapped = (c, run) switch
            {
                ('d', <= 4) => new string('d', run),
                ('m', <= 4) => new string('M', run),
                ('y', 2 or 4) => new string('y', run),
                ('H' or 'h', <= 2) => new string(c, run),
                ('M', <= 2) => new string('m', run),
                ('s', <= 2) => new string('s', run),
                ('t', 2) => "tt",
                _ => null,
            };
            if (mapped is null)
                return null;
            result.Append(mapped);
            specifiers++;
            i += run;
        }

        if (specifiers == 0)
            return null;
        // A custom format of one character is read by .NET as a standard format unless it is marked.
        return result.Length == 1 ? "%" + result : result.ToString();
    }

    private static bool TryDate(string pattern, string value, out DateTime date)
        => DateTime.TryParseExact(value.Trim(), IsoDates, CultureInfo.InvariantCulture, DateTimeStyles.None, out date)
           || DateTime.TryParseExact(value.Trim(), pattern, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    private static void Literal(StringBuilder result, char c)
    {
        if (char.IsAsciiLetter(c) || c is '\'' or '"' or '\\' or '%' or '/' or ':')
            result.Append('\\');
        result.Append(c);
    }

    /// <summary>The number's magnitude, rounded to the format's decimals, with its separators.</summary>
    private static string Digits(double number, PdfFieldFormat format)
    {
        var decimals = Math.Clamp(format.Decimals, 0, 15);
        var rounded = Math.Round((decimal)Math.Abs(number), decimals, MidpointRounding.AwayFromZero);
        var plain = rounded.ToString("F" + decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        var point = plain.IndexOf('.', StringComparison.Ordinal);
        var whole = point < 0 ? plain : plain[..point];
        var fraction = point < 0 ? "" : plain[(point + 1)..];
        var (thousands, separator) = format.Separators switch
        {
            PdfNumberSeparators.CommaAndDot => (",", "."),
            PdfNumberSeparators.Dot => ("", "."),
            PdfNumberSeparators.DotAndComma => (".", ","),
            _ => ("", ","),
        };

        var grouped = new StringBuilder(whole.Length + whole.Length / 3);
        for (var i = 0; i < whole.Length; i++)
        {
            if (i > 0 && (whole.Length - i) % 3 == 0)
                grouped.Append(thousands);
            grouped.Append(whole[i]);
        }

        return fraction.Length == 0 ? grouped.ToString() : grouped + separator + fraction;
    }
}
