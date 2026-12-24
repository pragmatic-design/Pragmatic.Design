using Pragmatic.Imaging.Codecs.Fonts;
using Pragmatic.Pdf.Graphics;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>Lines and item lists for reuse: a document rents what one row needs and gives it back.</summary>
internal sealed class LayoutPool
{
    private readonly Stack<Line> _lines = new();
    private readonly Stack<List<Line>> _lineLists = new();
    private readonly Stack<List<InlineItem>> _itemLists = new();

    public Line RentLine()
    {
        if (!_lines.TryPop(out var line))
            return new Line();
        line.Reset();
        return line;
    }

    public List<Line> RentLines() => _lineLists.TryPop(out var list) ? list : new List<Line>(2);

    public List<InlineItem> RentItems() => _itemLists.TryPop(out var list) ? list : new List<InlineItem>(16);

    /// <summary>Returns the lines in the list, and the list.</summary>
    public void Return(List<Line> lines)
    {
        foreach (var line in lines)
            _lines.Push(line);
        lines.Clear();
        _lineLists.Push(lines);
    }

    public void Return(List<InlineItem> items)
    {
        items.Clear();
        _itemLists.Push(items);
    }
}
