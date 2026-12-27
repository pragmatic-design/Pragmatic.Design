namespace Pragmatic.Pdf;

/// <summary>Where a <see cref="PdfStamp" /> sits on a page, as the page is shown: its rotation applied.</summary>
public enum PdfStampAnchor
{
    /// <summary>The top left corner.</summary>
    TopLeft,

    /// <summary>The middle of the top edge.</summary>
    TopCenter,

    /// <summary>The top right corner.</summary>
    TopRight,

    /// <summary>The middle of the left edge.</summary>
    MiddleLeft,

    /// <summary>The centre of the page.</summary>
    Center,

    /// <summary>The middle of the right edge.</summary>
    MiddleRight,

    /// <summary>The bottom left corner.</summary>
    BottomLeft,

    /// <summary>The middle of the bottom edge: where a page number goes.</summary>
    BottomCenter,

    /// <summary>The bottom right corner.</summary>
    BottomRight,
}
