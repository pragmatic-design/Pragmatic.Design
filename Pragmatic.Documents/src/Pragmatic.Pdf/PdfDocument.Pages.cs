using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Pages;
using Pragmatic.Pdf.Reading;
using Pragmatic.Result;

namespace Pragmatic.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>
    ///     Makes the pages named the document's pages, in that order: a page left out is removed, a page named twice appears
    ///     twice. Pages are numbered as they are now, from 1.
    /// </summary>
    /// <param name="order">The page numbers, in their new order.</param>
    /// <exception cref="ArgumentException"><paramref name="order" /> is empty: a document keeps at least one page.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A number names no page.</exception>
    /// <remarks>A page named again is a copy that shows the same content, without the annotations, which stay with the first.</remarks>
    public void ArrangePages(IReadOnlyList<int> order)
    {
        ArgumentNullException.ThrowIfNull(order);
        if (order.Count == 0)
            throw new ArgumentException("A document keeps at least one page.", nameof(order));
        var session = Session();
        var chosen = session.Select(order, nameof(order));
        var used = new HashSet<PdfPageEntry>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < chosen.Count; i++)
        {
            if (!used.Add(chosen[i]))
                chosen[i] = chosen[i].Duplicate(session.Update.Allocate());
        }

        session.Reorder(chosen);
    }

    /// <summary>Removes the pages named, numbered as they are now, from 1.</summary>
    /// <exception cref="ArgumentException">Every page would go: a document keeps at least one.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A number names no page.</exception>
    public void DeletePages(IReadOnlyList<int> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        var session = Session();
        var removed = new HashSet<PdfPageEntry>(session.Select(pages, nameof(pages)), ReferenceEqualityComparer.Instance);
        if (removed.Count == session.Pages.Count)
            throw new ArgumentException("Deleting every page leaves no document.", nameof(pages));
        session.Reorder(session.Pages.FindAll(p => !removed.Contains(p)));
    }

    /// <summary>Puts a copy of a page right after it: the same content, without the annotations, which stay with the original.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="page" /> names no page.</exception>
    public void DuplicatePage(int page)
    {
        var session = Session();
        var original = session.Page(page, nameof(page));
        var pages = new List<PdfPageEntry>(session.Pages);
        pages.Insert(page, original.Duplicate(session.Update.Allocate()));
        session.Reorder(pages);
    }

    /// <summary>
    ///     Turns the pages named, every page when null, by <paramref name="degrees" /> clockwise on top of the turn they have.
    /// </summary>
    /// <param name="degrees">A multiple of 90; negative turns anticlockwise.</param>
    /// <param name="pages">The page numbers, from 1; null for every page.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="degrees" /> is not a multiple of 90, or a number names no page.</exception>
    public void RotatePages(int degrees, IReadOnlyList<int>? pages = null)
    {
        if (degrees % 90 != 0)
            throw new ArgumentOutOfRangeException(nameof(degrees), degrees, "A page turns by multiples of 90 degrees.");
        var session = Session();
        foreach (var page in session.Select(pages, nameof(pages)))
        {
            var current = PdfPageInfoReader.Rotation(session.Resolve, page.Dictionary["Rotate"]);
            page.Dictionary.Set("Rotate", ((current + degrees) % 360 + 360) % 360);
            session.Changed(page);
        }
    }

    /// <summary>
    ///     Sets the region shown and printed of the pages named, every page when null, to <paramref name="box" />, in the page's
    ///     own points. The media box stays, so the content outside is hidden, not removed.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="box" /> has no area, or a number names no page.</exception>
    public void CropPages(PdfRectangle box, IReadOnlyList<int>? pages = null)
    {
        if (!(box.Width > 0 && box.Height > 0) || !double.IsFinite(box.Width) || !double.IsFinite(box.Height))
            throw new ArgumentOutOfRangeException(nameof(box), box, "The crop box must have a positive, finite width and height.");
        var session = Session();
        foreach (var page in session.Select(pages, nameof(pages)))
        {
            page.Dictionary.Set("CropBox", PdfArray.OfNumbers(box.Left, box.Bottom, box.Right, box.Top));
            session.Changed(page);
        }
    }

    /// <summary>
    ///     Puts pages of another document before page <paramref name="beforePage" /> of this one; one past the last page appends
    ///     them. The document is then written again as a new file holding both, so it can no longer be saved incrementally
    ///     (<see cref="CanSaveIncrementally" />), and the edits made to either one so far are part of it.
    /// </summary>
    /// <param name="beforePage">Where the pages go, from 1 to <see cref="PageCount" /> + 1.</param>
    /// <param name="source">The document the pages come from; it is read, not changed.</param>
    /// <param name="sourcePages">The pages of <paramref name="source" />, in the order to insert them; null for all of them.</param>
    /// <returns>Nothing, or the part of either file that could not be read; the document is then as it was.</returns>
    /// <exception cref="ArgumentException"><paramref name="source" /> is this document.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="beforePage" /> or a number in <paramref name="sourcePages" /> names no page.</exception>
    public VoidResult<PdfReadError> InsertPages(int beforePage, PdfDocument source, IReadOnlyList<int>? sourcePages = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (ReferenceEquals(source, this))
            throw new ArgumentException("A document's own pages are copied with ArrangePages or DuplicatePage.", nameof(source));
        if (beforePage < 1 || beforePage > PageCount + 1)
            throw new ArgumentOutOfRangeException(nameof(beforePage), beforePage, $"The position must be within 1 to {PageCount + 1}.");
        if (sourcePages is not null)
        {
            foreach (var page in sourcePages)
            {
                if (page < 1 || page > source.PageCount)
                    throw new ArgumentOutOfRangeException(nameof(sourcePages), page, $"The source has {source.PageCount} pages.");
            }
        }

        return Guarded(() =>
        {
            var target = Current();
            var inserted = source.Current();
            var selection = new List<(PdfDocumentReader Reader, int Page)>(target.PageCount + inserted.PageCount);
            for (var n = 1; n < beforePage; n++)
                selection.Add((target, n));
            if (sourcePages is null)
            {
                for (var n = 1; n <= inserted.PageCount; n++)
                    selection.Add((inserted, n));
            }
            else
            {
                foreach (var n in sourcePages)
                    selection.Add((inserted, n));
            }

            for (var n = beforePage; n <= target.PageCount; n++)
                selection.Add((target, n));
            using var output = new MemoryStream();
            PdfPageAssembly.AssembleTo(output, selection);
            Rebase(output.ToArray());
        });
    }

    /// <summary>The edit in progress, begun on the first edit.</summary>
    private PdfEditSession Session() => _session ??= new PdfEditSession(Reader);
}
