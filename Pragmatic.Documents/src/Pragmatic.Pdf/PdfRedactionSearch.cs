using System.Text.RegularExpressions;

namespace Pragmatic.Pdf;

/// <summary>
///     What <see cref="PdfDocument.FindRedactions" /> looks for: exactly one of <see cref="Text" />, <see cref="Pattern" /> and
///     <see cref="Preset" />. The text is searched line by line as extraction reads it, so a match does not run across lines.
/// </summary>
public sealed record PdfRedactionSearch
{
    /// <summary>Text to find as it is, every occurrence.</summary>
    public string? Text { get; init; }

    /// <summary>A regular expression; each match is an area.</summary>
    public Regex? Pattern { get; init; }

    /// <summary>A kind of personal data to find.</summary>
    public PdfRedactionPattern? Preset { get; init; }

    /// <summary>Whether <see cref="Text" /> matches regardless of case. A <see cref="Pattern" /> says so with its own options.</summary>
    public bool IgnoreCase { get; init; }

    /// <summary>The pages to search, from 1; null for every page.</summary>
    public IReadOnlyList<int>? Pages { get; init; }

    /// <summary>The colour the areas found are filled with, as <see cref="PdfRedactionArea.Fill" />.</summary>
    public PdfColor? Fill { get; init; } = PdfColor.Black;

    /// <summary>Text drawn over each area found, as <see cref="PdfRedactionArea.OverlayText" />.</summary>
    public string? OverlayText { get; init; }
}
