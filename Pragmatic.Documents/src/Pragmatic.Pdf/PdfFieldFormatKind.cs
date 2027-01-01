namespace Pragmatic.Pdf;

/// <summary>What a field's format action shows its value as.</summary>
public enum PdfFieldFormatKind
{
    /// <summary>A number, with a currency symbol when the format names one (<c>AFNumber_Format</c>).</summary>
    Number,

    /// <summary>A fraction shown as a percentage: 0.125 as 12.5% (<c>AFPercent_Format</c>).</summary>
    Percent,

    /// <summary>A date, or a date and time, in a pattern (<c>AFDate_FormatEx</c>).</summary>
    Date,
}
