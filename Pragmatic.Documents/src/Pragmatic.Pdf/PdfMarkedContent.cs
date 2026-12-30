namespace Pragmatic.Pdf;

/// <summary>A piece of a page's content a structure element owns: the content between a <c>BDC</c> carrying its MCID and the matching <c>EMC</c>.</summary>
public sealed record PdfMarkedContent
{
    /// <summary>The page whose content it is, from 1.</summary>
    public required int Page { get; init; }

    /// <summary>The marked-content identifier, unique on its page.</summary>
    public required int Mcid { get; init; }
}
