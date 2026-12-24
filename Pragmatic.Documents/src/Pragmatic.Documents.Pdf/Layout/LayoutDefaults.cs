using Pragmatic.Documents.Model;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>
///     The numbers Typst's defaults give a document, so the managed layout breaks pages where today's
///     engine does. Read from typst-library 0.13.1 (2026-10-18): <c>text/mod.rs</c> (size 11 pt, top edge
///     cap height, bottom edge baseline), <c>model/par.rs</c> (leading 0.65 em, spacing 1.2 em, not
///     justified), <c>model/heading.rs</c> (sizes 1.4 / 1.2 / 1 em, above 1.8 em for level 1 and 1.44 em
///     otherwise, below 0.75 em, sticky), <c>model/table.rs</c> (inset 5 pt), <c>model/footnote.rs</c>
///     (entry at 0.85 em with leading 0.5 em, indent 1 em, 0.05 em after the number; clearance 1 em above
///     a separator 30 % wide at 0.5 pt, gap 0.5 em before every entry, as typst-layout's
///     <c>flow/compose.rs</c> stacks them).
/// </summary>
internal static class LayoutDefaults
{
    /// <summary>Default text size, as the generator sets it (`set text(size: 11pt)`).</summary>
    public const double FontSize = 11;

    /// <summary>Space between the bottom edge of one line and the top edge of the next, in em.</summary>
    public const double Leading = 0.65;

    /// <summary>Space between paragraphs, in em.</summary>
    public const double ParagraphSpacing = 1.2;

    /// <summary>Heading sizes in em of the base size, by level (1-based; levels past the last take the last).</summary>
    public static readonly double[] HeadingSizes = [1.4, 1.2, 1.0, 1.0, 1.0, 1.0];

    /// <summary>Space above a heading, in em of the base size, by level: 1.8 for level 1, 1.44 for every other.</summary>
    public static readonly double[] HeadingAbove = [1.8, 1.44, 1.44, 1.44, 1.44, 1.44];

    /// <summary>Space below a heading, in em of the base size.</summary>
    public const double HeadingBelow = 0.75;

    /// <summary>Padding inside a table cell, in points (`inset: 5pt`).</summary>
    public const double TableInset = 5;

    /// <summary>Table stroke, in points (`stroke: 1pt`).</summary>
    public const double TableStroke = 1;

    /// <summary>Indent of each level of a table of contents, in em.</summary>
    public const double ListIndent = 1.5;

    /// <summary>The space between a list's marker column and its items' text, in em: Typst's body indent.</summary>
    public const double ListBodyIndent = 0.5;

    /// <summary>A footnote entry's text size, in em of the text that holds the mark.</summary>
    public const double FootnoteSize = 0.85;

    /// <summary>Leading between the lines of one footnote entry, in em of the entry's size.</summary>
    public const double FootnoteLeading = 0.5;

    /// <summary>Indent of an entry's first line, before its number, in em of the entry's size.</summary>
    public const double FootnoteIndent = 1.0;

    /// <summary>Space between an entry's number and its text, in em of the entry's size.</summary>
    public const double FootnoteNumberGap = 0.05;

    /// <summary>Space between the body and the footnote separator, in em of the document's size.</summary>
    public const double FootnoteClearance = 1.0;

    /// <summary>Space before every footnote entry, in em of the document's size.</summary>
    public const double FootnoteGap = 0.5;

    /// <summary>The separator's length as a share of the content width, and its thickness in points.</summary>
    public const double FootnoteSeparatorLength = 0.3;

    public const double FootnoteSeparatorStroke = 0.5;

    /// <summary>What the foot of a page grows by before one more entry: its gap, and the clearance and separator when it is the first.</summary>
    public static double FootnoteAreaBefore(bool first) => FontSize * FootnoteGap + (first ? FontSize * FootnoteClearance + FootnoteSeparatorStroke : 0);

    /// <summary>The families tried, in order, when the style names none or names one the machine lacks.</summary>
    public static readonly string[] FontFallbacks = ["Noto Sans", "Segoe UI", "Helvetica", "Arial", "Liberation Sans", "DejaVu Sans"];
}
