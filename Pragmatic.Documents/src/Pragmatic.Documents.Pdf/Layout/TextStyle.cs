using System.Globalization;
using Pragmatic.Documents.Model;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>
///     The formatting of a run of text once every cascade is resolved: what the shaper and the painter
///     need, with no nulls left. A block's style cascades into its runs as <see cref="NodeStyle" />
///     documents: the run's own value wins, property by property.
/// </summary>
internal sealed record TextStyle
{
    public static readonly TextStyle Default = new();

    public string? FontFamily { get; init; }

    public double FontSize { get; init; } = LayoutDefaults.FontSize;

    public int Weight { get; init; } = 400;

    public bool Italic { get; init; }

    public bool Underline { get; init; }

    public bool Strikethrough { get; init; }

    public VerticalPosition VerticalPosition { get; init; }

    public Paint Color { get; init; } = Paint.Black;

    public Paint? Highlight { get; init; }

    /// <summary>Extra space after every glyph, in points.</summary>
    public double LetterSpacing { get; init; }

    /// <summary>The link the text is part of: a URL, or <c>#name</c> for a bookmark in the document. Null for plain text.</summary>
    public string? Link { get; init; }

    /// <summary>The block's line height as a multiplier of the single line: 1 is Typst's pitch, 2 is double spacing.</summary>
    public double LineHeight { get; init; } = 1;

    /// <summary>
    ///     The space between one line's baseline and the next line's top edge: the leading scaled by the
    ///     line height, and the extra the next line's own height gains from it.
    /// </summary>
    public double GapBefore(double nextAscent) => FontSize * LayoutDefaults.Leading * LineHeight + nextAscent * (LineHeight - 1);

    /// <summary>This style with a node's style laid over it, property by property where the node sets one.</summary>
    public TextStyle Apply(NodeStyle? style)
    {
        if (style is null)
            return this;

        var result = this;
        if (style.FontFamily is { } family && family.Trim().Length > 0)
            result = result with { FontFamily = family.Trim() };
        if (style.FontSize is { } size && size > 0 && double.IsFinite(size))
            result = result with { FontSize = size };
        if (style.FontWeight is { } weight)
            result = result with { Weight = (int)weight };
        if (style.Italic is { } italic)
            result = result with { Italic = italic };
        if (style.Underline is { } underline)
            result = result with { Underline = underline };
        if (style.Strikethrough is { } strike)
            result = result with { Strikethrough = strike };
        if (style.VerticalPosition is { } position)
            result = result with { VerticalPosition = position };
        if (style.Color is { } color)
            result = result with { Color = Paint.Parse(color) };
        if (style.HighlightColor is { } highlight)
            result = result with { Highlight = highlight.Equals("none", StringComparison.OrdinalIgnoreCase) ? null : Paint.Parse(highlight) };
        if (style.LetterSpacing is { } spacing)
            result = result with { LetterSpacing = Units.Pt(spacing) };
        if (style.LineHeight is { } lineHeight && lineHeight > 0 && double.IsFinite(lineHeight))
            result = result with { LineHeight = lineHeight };
        return result;
    }

    /// <summary>The size glyphs are drawn at: smaller for a superscript or subscript.</summary>
    public double DrawnSize => VerticalPosition == VerticalPosition.None ? FontSize : FontSize * 0.6;

    /// <summary>How far the baseline moves for a superscript (up) or subscript (down), in points.</summary>
    public double Rise => VerticalPosition switch
    {
        VerticalPosition.Superscript => FontSize * 0.5,
        VerticalPosition.Subscript => -FontSize * 0.2,
        _ => 0,
    };
}
