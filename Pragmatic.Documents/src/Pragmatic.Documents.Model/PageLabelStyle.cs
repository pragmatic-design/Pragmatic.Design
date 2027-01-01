namespace Pragmatic.Documents.Model;

/// <summary>How a <see cref="PageLabel" /> writes the page's number: the styles of ISO 32000-2 §12.4.2.</summary>
public enum PageLabelStyle
{
    /// <summary>1, 2, 3.</summary>
    Decimal,

    /// <summary>i, ii, iii.</summary>
    LowerRoman,

    /// <summary>I, II, III.</summary>
    UpperRoman,

    /// <summary>a to z, then aa to zz, then aaa.</summary>
    LowerAlpha,

    /// <summary>A to Z, then AA to ZZ, then AAA.</summary>
    UpperAlpha,

    /// <summary>No number: the label is the prefix alone.</summary>
    None,
}
