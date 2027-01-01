namespace Pragmatic.Pdf;

/// <summary>How a number format shows a negative value, in the order of the <c>negStyle</c> argument of <c>AFNumber_Format</c>.</summary>
public enum PdfNegativeStyle
{
    /// <summary>A minus sign before the number and its currency: -€ 20.00.</summary>
    MinusSign,

    /// <summary>The number in red, with no sign.</summary>
    Red,

    /// <summary>The number in parentheses, with no sign: (20.00).</summary>
    Parentheses,

    /// <summary>The number in red and in parentheses.</summary>
    RedParentheses,
}
