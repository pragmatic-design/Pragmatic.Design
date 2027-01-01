using System.Globalization;
using System.Text;

namespace Pragmatic.Documents.Model;

/// <summary>
///     How the pages of a section are labelled, as a viewer shows them and a <see cref="FieldType.Page" /> field prints them:
///     roman numerals for a preface, «A-1» for an annex. The numbering starts again at <see cref="Start" /> on the section's
///     first page.
/// </summary>
public sealed record PageLabel
{
    /// <summary>How the number is written.</summary>
    public PageLabelStyle Style { get; init; } = PageLabelStyle.Decimal;

    /// <summary>Text before the number, such as <c>A-</c>; null for none.</summary>
    public string? Prefix { get; init; }

    /// <summary>The number of the section's first page. At least 1.</summary>
    public int Start { get; init; } = 1;

    /// <summary>The label of the section's page at <paramref name="index" />, from 0.</summary>
    public string Format(int index)
    {
        if (index < 0)
            throw new ArgumentOutOfRangeException(nameof(index), index, "A page index starts at 0.");
        if (Start < 1)
            throw new InvalidOperationException($"A page label starts at 1 or more, not {Start}.");

        var number = Start + index;
        var text = Style switch
        {
            PageLabelStyle.Decimal => number.ToString(CultureInfo.InvariantCulture),
            PageLabelStyle.LowerRoman => Roman(number).ToLowerInvariant(),
            PageLabelStyle.UpperRoman => Roman(number),
            PageLabelStyle.LowerAlpha => Alpha(number, 'a'),
            PageLabelStyle.UpperAlpha => Alpha(number, 'A'),
            _ => "",
        };
        return (Prefix ?? "") + text;
    }

    /// <summary>Roman numerals; past 3999, one M for every further thousand, as PDF viewers write them.</summary>
    private static string Roman(int number)
    {
        ReadOnlySpan<int> values = [1000, 900, 500, 400, 100, 90, 50, 40, 10, 9, 5, 4, 1];
        string[] symbols = ["M", "CM", "D", "CD", "C", "XC", "L", "XL", "X", "IX", "V", "IV", "I"];
        var builder = new StringBuilder();
        for (var i = 0; i < values.Length; i++)
        {
            while (number >= values[i])
            {
                builder.Append(symbols[i]);
                number -= values[i];
            }
        }

        return builder.ToString();
    }

    /// <summary>The letter for the number, repeated once for every further 26: 27 is <c>aa</c>, as ISO 32000-2 §12.4.2 asks.</summary>
    private static string Alpha(int number, char first)
    {
        var letter = (char)(first + (number - 1) % 26);
        return new string(letter, (number - 1) / 26 + 1);
    }
}
