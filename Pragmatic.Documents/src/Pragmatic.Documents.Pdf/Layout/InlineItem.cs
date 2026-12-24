using Pragmatic.Imaging.Codecs.Fonts;
using Pragmatic.Pdf.Graphics;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>
///     One unbreakable piece of a line, a word or a space, in one style: the glyph runs it is drawn
///     with (more than one when a glyph came from a fallback font) and its width.
/// </summary>
internal sealed class InlineItem
{
    public InlineItem(List<GlyphRun> runs, TextStyle style, double width, bool isSpace, string text)
    {
        Runs = runs;
        Style = style;
        Width = width;
        IsSpace = isSpace;
        Text = text;
    }

    /// <summary>
    ///     A value known only at the end (a page number): the item holds the room its widest value takes
    ///     and is painted later, into the page's late stream, right-aligned in that room.
    /// </summary>
    public LateField? Late { get; init; }

    /// <summary>The note this item is the mark of: measured for the foot of whichever page the item lands on.</summary>
    public FootnoteEntry? Footnote { get; init; }

    /// <summary>A list, not an interface: the painter walks it for every item of every line, and a boxed enumerator per walk adds up.</summary>
    public List<GlyphRun> Runs { get; }

    public TextStyle Style { get; }

    public double Width { get; }

    public bool IsSpace { get; }

    public string Text { get; }

    /// <summary>The height above the baseline a line holding this item needs, by the font's cap height, as Typst measures lines.</summary>
    public double Ascent => _ascent ??= ComputeAscent();

    private double? _ascent;

    private double ComputeAscent()
    {
        var ascent = 0.0;
        foreach (var run in Runs)
            ascent = Math.Max(ascent, run.Font.Font.CapHeight * run.Style.DrawnSize / run.Font.Font.UnitsPerEm);
        return Math.Max(ascent, Style.FontSize * 0.7 * (Style.DrawnSize / Style.FontSize));
    }
}
