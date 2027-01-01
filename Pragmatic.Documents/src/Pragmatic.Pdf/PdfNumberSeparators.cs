namespace Pragmatic.Pdf;

/// <summary>The separators a number format writes, in the order of the <c>sepStyle</c> argument of Acrobat's format functions.</summary>
public enum PdfNumberSeparators
{
    /// <summary>A comma between thousands and a dot before the decimals: 1,234.56.</summary>
    CommaAndDot,

    /// <summary>No thousands separator, a dot before the decimals: 1234.56.</summary>
    Dot,

    /// <summary>A dot between thousands and a comma before the decimals: 1.234,56.</summary>
    DotAndComma,

    /// <summary>No thousands separator, a comma before the decimals: 1234,56.</summary>
    Comma,
}
