using Pragmatic.Imaging.Codecs.Fonts;
using Pragmatic.Pdf.Graphics;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>Greedy line breaking: fill a line with items up to the width, break at spaces, split a word that alone exceeds the line.</summary>
internal static class LineBreaker
{
    /// <summary>Breaks <paramref name="items" /> into <paramref name="lines" />, rented from the pool; always at least one line.</summary>
    public static void Break(List<InlineItem> items, double width, double firstLineIndent, Pragmatic.Documents.Model.TextAlign align, TextShaper shaper, LayoutPool pool, List<Line> lines)
    {
        var current = pool.RentLine();
        var currentWidth = 0.0;
        var available = Math.Max(1, width - firstLineIndent);

        foreach (var original in items)
        {
            var item = original;
            while (true)
            {
                if (item.IsSpace && current.Items.Count == 0)
                    break; // a line never starts with a space

                if (currentWidth + item.Width <= available || current.Items.Count == 0 && item.Width <= available)
                {
                    current.Items.Add(item);
                    currentWidth += item.Width;
                    break;
                }

                if (current.Items.Count > 0)
                {
                    lines.Add(Compose(current, available, align, false));
                    current = pool.RentLine();
                    currentWidth = 0;
                    available = Math.Max(1, width);
                    continue;
                }

                // A single word wider than the line: split it at the last glyph that fits.
                var (head, tail) = Split(item, available, shaper);
                if (head is null)
                {
                    current.Items.Add(item);
                    currentWidth += item.Width;
                    break;
                }

                current.Items.Add(head);
                lines.Add(Compose(current, available, align, false));
                current = pool.RentLine();
                currentWidth = 0;
                available = Math.Max(1, width);
                item = tail!;
            }
        }

        if (current.Items.Count > 0 || lines.Count == 0)
            lines.Add(Compose(current, available, align, true));
        else
            pool.Return([current]);
    }

    /// <summary>The longest prefix that fits, measured without shaping; the two pieces then come from the cache, where they repeat.</summary>
    private static (InlineItem? Head, InlineItem? Tail) Split(InlineItem item, double available, TextShaper shaper)
    {
        var text = item.Text;
        for (var length = text.Length - 1; length >= 1; length--)
        {
            if (char.IsLowSurrogate(text[length]))
                continue;
            if (shaper.Measure(text.AsSpan(0, length), item.Style) <= available)
                return (shaper.CachedWord(text.AsSpan(0, length), item.Style), shaper.CachedWord(text.AsSpan(length), item.Style));
        }

        return (null, null);
    }

    private static Line Compose(Line line, double available, Pragmatic.Documents.Model.TextAlign align, bool last)
    {
        var items = line.Items;

        // Trailing spaces do not count towards the line's width or alignment.
        while (items.Count > 0 && items[^1].IsSpace)
            items.RemoveAt(items.Count - 1);

        var width = 0.0;
        var ascent = 0.0;
        var spaces = 0;
        foreach (var item in items)
        {
            width += item.Width;
            ascent = Math.Max(ascent, item.Ascent);
            if (item.IsSpace)
                spaces++;
        }

        var x = align switch
        {
            Pragmatic.Documents.Model.TextAlign.Center => (available - width) / 2,
            Pragmatic.Documents.Model.TextAlign.Right => available - width,
            _ => 0,
        };
        var stretch = align == Pragmatic.Documents.Model.TextAlign.Justify && !last && spaces > 0 ? (available - width) / spaces : 0;
        for (var i = 0; i < items.Count; i++)
        {
            line.Offsets.Add(x);
            x += items[i].Width + (items[i].IsSpace ? stretch : 0);
        }

        line.Width = align == Pragmatic.Documents.Model.TextAlign.Justify && !last ? available : width;
        line.Ascent = ascent;
        return line;
    }
}
