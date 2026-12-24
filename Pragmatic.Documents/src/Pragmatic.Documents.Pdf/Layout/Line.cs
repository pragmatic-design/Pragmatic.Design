using Pragmatic.Imaging.Codecs.Fonts;
using Pragmatic.Pdf.Graphics;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>
///     A line of items ready to draw: where each starts, and the line's metrics. Lines are rented from a
///     <see cref="LayoutPool" /> and returned once drawn, so a long table reuses a handful of them.
/// </summary>
internal sealed class Line
{
    public List<InlineItem> Items { get; } = new(8);

    /// <summary>The x of each item from the line's left edge, after alignment and justification.</summary>
    public List<double> Offsets { get; } = new(8);

    public double Width { get; set; }

    public double Ascent { get; set; }

    public void Reset()
    {
        Items.Clear();
        Offsets.Clear();
        Width = 0;
        Ascent = 0;
    }
}
