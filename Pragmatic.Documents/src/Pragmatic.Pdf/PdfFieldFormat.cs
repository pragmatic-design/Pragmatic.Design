namespace Pragmatic.Pdf;

/// <summary>
///     How a text field shows its value, read from its format action: one call to a function of Acrobat's <c>AForm</c> library,
///     recognised by its text and never run. The value a field holds stays as it was typed or filled (<c>1234.5</c>,
///     <c>2026-03-05</c>); the format decides what its appearance shows (<c>€ 1,234.50</c>, <c>05/03/2026</c>).
/// </summary>
public sealed record PdfFieldFormat
{
    /// <summary>A number, a percentage or a date.</summary>
    public required PdfFieldFormatKind Kind { get; init; }

    /// <summary>The digits after the decimal separator of a number or a percentage.</summary>
    public int Decimals { get; init; }

    /// <summary>The separators of a number or a percentage.</summary>
    public PdfNumberSeparators Separators { get; init; }

    /// <summary>How a negative number is shown.</summary>
    public PdfNegativeStyle Negative { get; init; }

    /// <summary>The currency symbol of a number, spaces included as the format gives them; empty for none.</summary>
    public string Currency { get; init; } = "";

    /// <summary>Whether the currency symbol goes before the number; after it otherwise.</summary>
    public bool CurrencyFirst { get; init; }

    /// <summary>Whether a percentage puts the percent sign before the number.</summary>
    public bool PercentFirst { get; init; }

    /// <summary>
    ///     The pattern of a date, in Acrobat's notation: <c>d</c>, <c>dd</c>, <c>ddd</c>, <c>dddd</c> for the day,
    ///     <c>m</c>, <c>mm</c>, <c>mmm</c>, <c>mmmm</c> for the month, <c>yy</c>, <c>yyyy</c> for the year, <c>H</c>, <c>HH</c>,
    ///     <c>h</c>, <c>hh</c>, <c>M</c>, <c>MM</c>, <c>s</c>, <c>ss</c>, <c>tt</c> for the time; names in English.
    /// </summary>
    public string? DatePattern { get; init; }

    /// <summary>The script the format was read from.</summary>
    public required string Script { get; init; }
}
