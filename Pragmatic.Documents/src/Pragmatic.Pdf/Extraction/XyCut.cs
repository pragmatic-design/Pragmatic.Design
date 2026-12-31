namespace Pragmatic.Pdf.Extraction;

/// <summary>
///     Lines put in reading order by recursive XY-cut: a region is split at the blank vertical bands that run through it
///     (column gutters), read left to right; a region with none is split at its blank horizontal bands, read top to bottom;
///     a region with neither is read top to bottom, then left to right. A band counts when it is wider than the median font
///     height of the lines (vertical) or than half of it (horizontal), so word spacing and leading do not cut.
/// </summary>
internal static class XyCut
{
    private const int MaxDepth = 64;

    public static List<LineGroup> Order(List<LineGroup> lines)
    {
        if (lines.Count < 2)
            return lines;
        var heights = lines.Select(l => l.Box.Height).Order().ToList();
        var median = Math.Max(heights[heights.Count / 2], 1e-6);
        var ordered = new List<LineGroup>(lines.Count);
        Cut(lines, median, ordered, 0);
        return ordered;
    }

    private static void Cut(List<LineGroup> region, double median, List<LineGroup> into, int depth)
    {
        if (region.Count > 1 && depth < MaxDepth)
        {
            var columns = Split(region, l => (l.Box.Left, l.Box.Right), median);
            if (columns.Count > 1)
            {
                foreach (var column in columns)
                    Cut(column, median, into, depth + 1);
                return;
            }

            // Top to bottom: the bands are split on the negated y, so the topmost comes first.
            var bands = Split(region, l => (-l.Box.Top, -l.Box.Bottom), 0.5 * median);
            if (bands.Count > 1)
            {
                foreach (var band in bands)
                    Cut(band, median, into, depth + 1);
                return;
            }
        }

        into.AddRange(region.OrderByDescending(l => Math.Round(l.Box.Top / (0.5 * median))).ThenBy(l => l.Box.Left));
    }

    /// <summary>The lines grouped by the gaps wider than <paramref name="gap" /> in their projection on one axis, low end first.</summary>
    private static List<List<LineGroup>> Split(List<LineGroup> region, Func<LineGroup, (double Low, double High)> extent, double gap)
    {
        var sorted = region.OrderBy(l => extent(l).Low).ToList();
        var groups = new List<List<LineGroup>> { new() { sorted[0] } };
        var reach = extent(sorted[0]).High;
        for (var i = 1; i < sorted.Count; i++)
        {
            var (low, high) = extent(sorted[i]);
            if (low - reach > gap)
                groups.Add([]);
            groups[^1].Add(sorted[i]);
            reach = Math.Max(reach, high);
        }

        return groups;
    }
}
