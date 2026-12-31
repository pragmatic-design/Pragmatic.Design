using System.Text;

namespace Pragmatic.Pdf.Security;

/// <summary>
///     SASLprep (RFC 4013), the stringprep profile ISO 32000-2 §7.6.4.3.3 prepares the passwords of revisions 5 and 6 with:
///     map (B.1 to nothing, non-ASCII spaces to U+0020), NFKC, refuse the prohibited output, check the bidirectional rule of
///     RFC 3454 §6. Unassigned code points are let through, as RFC 3454 allows for queries: a password is matched, not stored.
/// </summary>
/// <remarks>
///     The tables are RFC 3454's, on Unicode 3.2 (<see cref="SaslPrepTables" />). NFKC is the framework's, on its own
///     Unicode version; the two agree on every character Unicode 3.2 assigned, which are the only ones RFC 3454 speaks of.
/// </remarks>
internal static class SaslPrep
{
    /// <summary>The prepared form of <paramref name="value" />; throws when SASLprep refuses it.</summary>
    public static string Prepare(string value)
        => TryPrepare(value) ?? throw new ArgumentException("SASLprep (RFC 4013) refuses the string: a prohibited character or a mix of directions.", nameof(value));

    /// <summary>The prepared form of <paramref name="value" />, or null when SASLprep refuses it.</summary>
    public static string? TryPrepare(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var mapped = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length;)
        {
            if (Rune.DecodeFromUtf16(value.AsSpan(i), out var rune, out var consumed) != System.Buffers.OperationStatus.Done)
                return null; // a lone surrogate: table C.5
            i += consumed;
            // A non-character is prohibited (C.4) and NFKC leaves it as it is, so refusing it here gives the same answer, and
            // spares the framework's normalization, which throws on one.
            if (rune.Value is >= 0xFDD0 and <= 0xFDEF || (rune.Value & 0xFFFE) == 0xFFFE)
                return null;
            if (In(SaslPrepTables.MappedToNothing, rune.Value))
                continue;
            if (In(SaslPrepTables.NonAsciiSpace, rune.Value))
                mapped.Append(' ');
            else
                mapped.Append(rune.ToString());
        }

        var normalized = mapped.ToString().Normalize(NormalizationForm.FormKC);
        if (normalized.Length == 0)
            return normalized;

        var runes = normalized.EnumerateRunes().Select(r => r.Value).ToArray();
        var rightToLeft = In(SaslPrepTables.RandALCat, runes[0]);
        // RFC 3454 §6: with any R or AL character, the first and the last are R or AL, and no character is L.
        if (rightToLeft && !In(SaslPrepTables.RandALCat, runes[^1]))
            return null;
        foreach (var codePoint in runes)
        {
            if (In(SaslPrepTables.Prohibited, codePoint))
                return null;
            if (rightToLeft ? In(SaslPrepTables.LCat, codePoint) : In(SaslPrepTables.RandALCat, codePoint))
                return null;
        }

        return normalized;
    }

    /// <summary>Whether a code point is in a table of inclusive ranges, first and last in turn, sorted.</summary>
    private static bool In(ReadOnlySpan<int> ranges, int codePoint)
    {
        var low = 0;
        var high = ranges.Length / 2 - 1;
        while (low <= high)
        {
            var middle = (low + high) / 2;
            if (codePoint < ranges[middle * 2])
                high = middle - 1;
            else if (codePoint > ranges[middle * 2 + 1])
                low = middle + 1;
            else
                return true;
        }

        return false;
    }
}
