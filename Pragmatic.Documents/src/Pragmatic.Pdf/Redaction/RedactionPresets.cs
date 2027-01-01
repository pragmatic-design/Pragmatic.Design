using System.Text.RegularExpressions;

namespace Pragmatic.Pdf.Redaction;

/// <summary>
///     The patterns of <see cref="PdfRedactionPattern" />, each with the check that tells a real one from text shaped like
///     it: the IBAN's check digits (ISO 7064 mod 97-10), the fiscal code's check letter.
/// </summary>
internal static partial class RedactionPresets
{
    // The value of a digit (0 to 9) or letter (A to Z) in an odd place of a fiscal code: digits as the first ten letters.
    private static readonly int[] OddValues = [1, 0, 5, 7, 9, 13, 15, 17, 19, 21, 2, 4, 18, 20, 11, 3, 6, 8, 12, 14, 16, 10, 22, 25, 24, 23];

    public static Regex Pattern(PdfRedactionPattern preset) => preset switch
    {
        PdfRedactionPattern.Email => Email(),
        PdfRedactionPattern.Iban => Iban(),
        PdfRedactionPattern.ItalianFiscalCode => FiscalCode(),
        _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, "Not a pattern this library knows."),
    };

    /// <summary>
    ///     The part of <paramref name="match" /> that is one of <paramref name="preset" />, from its start: the whole of it, for an
    ///     IBAN the longest run of its groups whose check digits are right; 0 when none is.
    /// </summary>
    public static int Accept(PdfRedactionPattern preset, string match) => preset switch
    {
        PdfRedactionPattern.Iban => IbanLength(match),
        PdfRedactionPattern.ItalianFiscalCode => FiscalCodeValid(match) ? match.Length : 0,
        _ => match.Length,
    };

    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9\-]+(?:\.[A-Za-z0-9\-]+)*\.[A-Za-z]{2,}", RegexOptions.CultureInvariant)]
    private static partial Regex Email();

    [GeneratedRegex(@"\b[A-Z]{2}[0-9]{2}(?: ?[A-Z0-9]){11,30}\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex Iban();

    [GeneratedRegex(@"\b[A-Z]{6}[0-9LMNPQRSTUV]{2}[ABCDEHLMPRST][0-9LMNPQRSTUV]{2}[A-Z][0-9LMNPQRSTUV]{3}[A-Z]\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex FiscalCode();

    // A candidate ends at a group boundary, so words after an IBAN written in groups are left out until the digits check; a
    // shorter prefix is tried only where a space ends a group, never at every length, or one in 97 would pass by chance.
    private static int IbanLength(string match)
    {
        for (var end = match.Length; end > 0; end = match.LastIndexOf(' ', end - 1))
        {
            var compact = match[..end].Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();
            if (compact.Length is >= 15 and <= 34 && IbanChecks(compact))
                return end;
        }

        return 0;
    }

    private static bool IbanChecks(string iban)
    {
        // The first four characters moved to the end, letters as 10 to 35, the number taken modulo 97 must be 1.
        var remainder = 0;
        foreach (var c in iban[4..] + iban[..4])
        {
            var value = c is >= '0' and <= '9' ? c - '0' : c is >= 'A' and <= 'Z' ? c - 'A' + 10 : -1;
            if (value < 0)
                return false;
            remainder = (value >= 10 ? remainder * 100 + value : remainder * 10 + value) % 97;
        }

        return remainder == 1;
    }

    // The check letter: characters in odd places (the first, the third…) valued through OddValues, those in even places as
    // their digit or letter index, summed modulo 26 (the decree of the Ministry of Finance of 23 December 1976).
    private static bool FiscalCodeValid(string code)
    {
        var upper = code.ToUpperInvariant();
        var sum = 0;
        for (var i = 0; i < 15; i++)
        {
            var c = upper[i];
            var index = c is >= '0' and <= '9' ? c - '0' : c - 'A';
            sum += i % 2 == 0 ? OddValues[index] : index;
        }

        return upper[15] == (char)('A' + sum % 26);
    }
}
