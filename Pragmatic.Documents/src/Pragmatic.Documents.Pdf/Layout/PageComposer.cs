using Pragmatic.Documents.Model;
using Pragmatic.Documents.Pdf.Layout.Tagging;
using Pragmatic.Pdf.Archive;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Writing;
using Pragmatic.Pdf.Graphics;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>
///     Paints onto one page in the model's coordinates, points from the top-left corner, and closes it
///     into a page object. The page's header and footer are not painted here: they are written at the
///     end, when the page count is known, into a second content stream the page already references.
/// </summary>
internal sealed partial class PageComposer : IDisposable
{
    private readonly ContentStreamBuilder _body = new();
    private EmbeddedFont? _font;
    private double _fontSize = -1;
    private Rgb? _fill;
    private Rgb? _stroke;
    private double _lineWidth = -1;

    private readonly StructureTree _tree;
    private readonly int _structParents;

    public PageComposer(PageGeometry geometry, int pageNumber, PdfReference reference, StructureTree tree)
    {
        Geometry = geometry;
        PageNumber = pageNumber;
        Reference = reference;
        Y = geometry.Top;
        _tree = tree;
        _structParents = tree.BeginPage(reference);
    }

    public PageGeometry Geometry { get; }

    /// <summary>One-based, over the whole document.</summary>
    public int PageNumber { get; }

    /// <summary>The page object, allocated when the page opens so destinations and outlines can point at it before it is written.</summary>
    public PdfReference Reference { get; }

    /// <summary>The link rectangles painted on this page, in PDF coordinates, with their targets.</summary>
    public List<(string Href, double Left, double Bottom, double Right, double Top)> Links { get; } = [];

    /// <summary>
    ///     The fields on this page whose value comes at the end: where their room is (left and right edges, baseline, in PDF
    ///     coordinates), their style, and the structure tag and MCID reserved for the value as content of its element.
    /// </summary>
    public List<(LateField Field, double Left, double Right, double Baseline, TextStyle Style, string Tag, int Mcid)> LateFields { get; } = [];

    /// <summary>The footnotes whose marks landed on this page, in order; their area is taken from the foot of the content box.</summary>
    public List<FootnoteEntry> Footnotes { get; } = [];

    /// <summary>The height of the footnote area: clearance, separator, and every entry with its gap.</summary>
    public double FootnoteHeight { get; private set; }

    /// <summary>The flow cursor: how far down the page, in points from the top edge.</summary>
    public double Y { get; set; }

    public double Remaining => Geometry.ContentBottom - FootnoteHeight - Y;

    public ContentStreamBuilder Content => _body;

    // A local origin: inside BeginOrigin/EndOrigin the stream is translated there, so what a table row
    // draws is written with coordinates relative to the row and reads the same from one row to the
    // next; Flate then packs the rows far tighter. Links and late fields keep page coordinates.
    private bool _translated;
    private double _originX;
    private double _originTop;
    private (EmbeddedFont? Font, double FontSize, Rgb? Fill, Rgb? Stroke, double LineWidth, BorderStyle Dash) _saved;

    /// <summary>Starts drawing relative to (<paramref name="x" />, <paramref name="top" />), page coordinates from the top-left, inside a saved graphics state.</summary>
    public void BeginOrigin(double x, double top)
    {
        if (_translated)
            throw new InvalidOperationException("An origin is already open.");
        EndMarking();
        _body.SaveState();
        _body.Transform(1, 0, 0, 1, x, Geometry.Height - top);
        _saved = (_font, _fontSize, _fill, _stroke, _lineWidth, _dash);
        _translated = true;
        _originX = x;
        _originTop = top;
    }

    /// <summary>Ends the local origin: the graphics state, and what the composer remembers of it, go back to before.</summary>
    public void EndOrigin()
    {
        if (!_translated)
            return;
        EndMarking();
        _body.RestoreState();
        (_font, _fontSize, _fill, _stroke, _lineWidth, _dash) = _saved;
        _translated = false;
        _originX = 0;
        _originTop = 0;
    }

    private double LocalX(double x) => x - _originX;

    /// <summary>The PDF y of a page coordinate measured from the top, in the current origin.</summary>
    private double LocalY(double fromTop) => (_translated ? _originTop : Geometry.Height) - fromTop;

    /// <summary>Draws a line of text with its baseline at <paramref name="baseline" /> from the top, starting at <paramref name="x" /> from the left edge.</summary>
    public void DrawLine(Line line, double x, double baseline)
    {
        MarkContent();
        DrawLine(_body, line, LocalX(x), baseline, _translated ? _originTop : Geometry.Height, ref _font, ref _fontSize, ref _fill);
        CollectLinks(line, x, baseline);
        for (var i = 0; i < line.Items.Count; i++)
        {
            if (line.Items[i].Late is { } late)
            {
                var (tag, mcid) = ReserveMark();
                LateFields.Add((late, x + line.Offsets[i], x + line.Offsets[i] + line.Items[i].Width, Geometry.Height - baseline, line.Items[i].Style, tag, mcid));
            }
            if (line.Items[i].Footnote is { } note)
            {
                FootnoteHeight += LayoutDefaults.FootnoteAreaBefore(Footnotes.Count == 0) + note.Height;
                Footnotes.Add(note);
            }
        }
    }

    /// <summary>One rectangle per stretch of linked items on the line, from the ascent to a little under the baseline.</summary>
    private void CollectLinks(Line line, double x, double baseline)
    {
        var pdfBaseline = Geometry.Height - baseline;
        string? current = null;
        var left = 0.0;
        var right = 0.0;
        var size = 0.0;
        for (var i = 0; i <= line.Items.Count; i++)
        {
            var href = i < line.Items.Count ? line.Items[i].Style.Link : null;
            if (href is not null && href == current)
            {
                right = x + line.Offsets[i] + line.Items[i].Width;
                continue;
            }

            if (current is not null)
                Links.Add((current, left, pdfBaseline - size * 0.25, right, pdfBaseline + size * 0.75));
            current = href;
            if (href is not null)
            {
                left = x + line.Offsets[i];
                right = left + line.Items[i].Width;
                size = line.Items[i].Style.FontSize;
            }
        }
    }

    /// <summary>Paints a line into any content stream: shared by the page body and the late header and footer streams.</summary>
    public static void DrawLine(ContentStreamBuilder content, Line line, double x, double baseline, double pageHeight, ref EmbeddedFont? font, ref double fontSize, ref Rgb? fill)
    {
        var pdfBaseline = pageHeight - baseline;

        // Highlights first, under the glyphs.
        for (var i = 0; i < line.Items.Count; i++)
        {
            var item = line.Items[i];
            if (item.Style.Highlight is not { } highlight)
                continue;
            if (item.Runs.Count == 0)
                continue;
            var size = item.Style.FontSize;
            content.SetFillColor(highlight.R, highlight.G, highlight.B);
            fill = highlight;
            content.Rectangle(x + line.Offsets[i], pdfBaseline - size * 0.25, item.Width, size * 1.05);
            content.Fill();
        }

        // One TJ array per stretch of runs in the same font, size, colour and rise: the gaps between
        // items (word spaces that were stretched, fallback switches) become adjustments inside it.
        content.BeginText();
        var open = false;
        var penX = 0.0; // where the pen is, in page units, while an array is open
        double? rise = null;
        for (var i = 0; i < line.Items.Count; i++)
        {
            // Spaces are drawn too: readers find word boundaries in the space glyph, not in the gap. A late
            // field is not drawn here: its value is painted at the end, into its reserved room.
            var item = line.Items[i];
            if (item.Runs.Count == 0 || item.Late is not null)
                continue;
            var runX = x + line.Offsets[i];
            foreach (var run in item.Runs)
            {
                var sameState = open && ReferenceEquals(run.Font, font) && run.Style.DrawnSize == fontSize && fill == run.Style.Color && rise == run.Style.Rise;
                if (!sameState)
                {
                    if (open)
                        content.EndShowGlyphs();
                    if (!ReferenceEquals(run.Font, font) || run.Style.DrawnSize != fontSize)
                    {
                        content.SetFont(run.Font.ResourceName, run.Style.DrawnSize);
                        font = run.Font;
                        fontSize = run.Style.DrawnSize;
                    }

                    if (fill != run.Style.Color)
                    {
                        content.SetFillColor(run.Style.Color.R, run.Style.Color.G, run.Style.Color.B);
                        fill = run.Style.Color;
                    }

                    rise = run.Style.Rise;
                    content.SetTextPosition(runX, pdfBaseline + run.Style.Rise);
                    content.BeginShowGlyphs();
                    open = true;
                    penX = runX;
                }
                else if (Math.Abs(runX - penX) > 0.0005)
                {
                    // The gap to this run, as a TJ adjustment: positive moves left, so a gap is negative.
                    content.AppendGap(-(int)Math.Round((runX - penX) * 1000.0 / fontSize));
                    penX = runX;
                }

                content.AppendGlyphs(run.Glyphs, run.Adjustments);
                penX += run.Width;
                runX += run.Width;
            }
        }

        if (open)
            content.EndShowGlyphs();
        content.EndText();

        // Underlines and strikes over the glyphs.
        for (var i = 0; i < line.Items.Count; i++)
        {
            var item = line.Items[i];
            if (!item.Style.Underline && !item.Style.Strikethrough)
                continue;
            var size = item.Style.FontSize;
            var color = item.Style.Color;
            if (fill != color)
            {
                content.SetFillColor(color.R, color.G, color.B);
                fill = color;
            }

            if (item.Style.Underline)
            {
                content.Rectangle(x + line.Offsets[i], pdfBaseline - size * 0.12, item.Width, size * 0.05);
                content.Fill();
            }

            if (item.Style.Strikethrough)
            {
                content.Rectangle(x + line.Offsets[i], pdfBaseline + size * 0.28, item.Width, size * 0.05);
                content.Fill();
            }
        }
    }

    /// <summary>
    ///     Writes the page: its body stream now, and a page object whose contents are the body followed by
    ///     the late stream the caller will write at the end.
    /// </summary>
    public void Close(PdfDocumentWriter document, PdfReference resources, PdfReference lateContent, PdfCompression compression)
    {
        EndMarking();
        var body = document.File.WriteStream(new PdfDictionary(), _body.Written, compression);
        var page = new PdfDictionary()
            .Set("MediaBox", PdfArray.OfNumbers(0, 0, Geometry.Width, Geometry.Height))
            .Set("Resources", resources)
            .Set("Contents", new PdfArray().Add(body).Add(lateContent))
            .Set("StructParents", _structParents);
        _tree.EndPage();

        if (Links.Count > 0)
        {
            var annotations = new PdfArray(Links.Count);
            foreach (var (href, left, bottom, right, top) in Links)
            {
                var annotation = new PdfDictionary()
                    .Set("Type", "Annot")
                    .Set("Subtype", "Link")
                    .Set("Rect", PdfArray.OfNumbers(left, bottom, right, top))
                    .Set("Border", PdfArray.OfNumbers(0, 0, 0))
                    .Set("F", 4); // printable, as PDF/A asks of every annotation
                if (href.StartsWith('#'))
                    annotation.Set("Dest", new PdfString(System.Text.Encoding.UTF8.GetBytes(href[1..]))); // a named destination, resolved at the end
                else
                    annotation.Set("A", new PdfDictionary().Set("S", "URI").Set("URI", new PdfString(System.Text.Encoding.UTF8.GetBytes(href))));
                annotations.Add(document.File.Write(annotation));
            }

            page.Set("Annots", annotations);
        }

        document.AddPage(Reference, page);
    }

    public void Dispose() => _body.Dispose();
}
