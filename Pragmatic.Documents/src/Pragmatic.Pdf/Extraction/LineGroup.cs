namespace Pragmatic.Pdf.Extraction;

/// <summary>A line being built: its words as ranges of the page's characters, and the box around what it holds so far.</summary>
internal sealed class LineGroup
{
    private bool _empty = true;

    public List<(int Start, int Count)> Words { get; } = [];

    public PdfRectangle Box { get; private set; }

    public void Include(PdfRectangle box)
    {
        Box = _empty ? box : PageTextBuilder.Union(Box, box);
        _empty = false;
    }
}
