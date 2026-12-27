using Pragmatic.Pdf.Editing;
using Pragmatic.Result;

namespace Pragmatic.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>
    ///     Paints stamps onto the pages: text with <c>{page}</c> and <c>{pages}</c> filled in per page, images, or both. The
    ///     original content is not changed; it is drawn between the stamps that go under it and those that go over it.
    /// </summary>
    /// <param name="stamps">The stamps, painted in order: a later one over an earlier one.</param>
    /// <returns>Nothing, or the part of the file that could not be read; the document is then as it was.</returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="stamps" /> is empty, a stamp has neither text nor an image, or an image is neither a PNG nor a JPEG.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">A size or an opacity is out of range, or a stamp names a page the document lacks.</exception>
    public VoidResult<PdfReadError> Stamp(IReadOnlyList<PdfStamp> stamps)
    {
        ArgumentNullException.ThrowIfNull(stamps);
        if (stamps.Count == 0)
            throw new ArgumentException("At least one stamp is required.", nameof(stamps));
        foreach (var stamp in stamps)
        {
            ArgumentNullException.ThrowIfNull(stamp, nameof(stamps));
            if (string.IsNullOrEmpty(stamp.Text) && stamp.Image is null)
                throw new ArgumentException("A stamp needs text or an image.", nameof(stamps));
            if (!(stamp.FontSize > 0) || !double.IsFinite(stamp.FontSize))
                throw new ArgumentOutOfRangeException(nameof(stamps), stamp.FontSize, "A stamp's font size must be positive.");
            if (!(stamp.Opacity is >= 0 and <= 1))
                throw new ArgumentOutOfRangeException(nameof(stamps), stamp.Opacity, "A stamp's opacity is from 0 to 1.");
            if (stamp.ImageWidth is <= 0 || stamp.ImageHeight is <= 0)
                throw new ArgumentOutOfRangeException(nameof(stamps), "A stamp's image size must be positive.");
            if (stamp.Pages is not null)
            {
                foreach (var page in stamp.Pages)
                {
                    if (page < 1 || page > PageCount)
                        throw new ArgumentOutOfRangeException(nameof(stamps), page, $"The document has {PageCount} pages.");
                }
            }
        }

        return Guarded(() => PdfStamper.Stamp(Session(), stamps));
    }

    /// <summary>Adds annotations to the pages they name: notes, highlights, rectangles, links. Those the pages have stay.</summary>
    /// <returns>Nothing, or the part of the file that could not be read; the document is then as it was.</returns>
    /// <exception cref="ArgumentException">A link has neither a web address nor a target page, or its address is relative.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An annotation or a link names a page the document lacks.</exception>
    public VoidResult<PdfReadError> AddAnnotations(IReadOnlyList<PdfAnnotation> annotations)
    {
        ArgumentNullException.ThrowIfNull(annotations);
        return Guarded(() => PdfAnnotations.Add(Session(), annotations));
    }

    /// <summary>Every annotation on every page, in page order and, on a page, in the order the page lists them; the edits made counted.</summary>
    /// <returns>The annotations, or the part of the file that could not be read.</returns>
    public Result<IReadOnlyList<PdfAnnotationInfo>, PdfReadError> ReadAnnotations()
        => Guarded<IReadOnlyList<PdfAnnotationInfo>>(() => PdfAnnotations.Read(Session()));

    /// <summary>Removes the annotations <paramref name="remove" /> picks, of any kind, form fields' widgets included.</summary>
    /// <param name="remove">Called with each annotation as <see cref="ReadAnnotations" /> describes it; true removes it.</param>
    /// <returns>How many were removed, or the part of the file that could not be read; the document is then as it was.</returns>
    public Result<int, PdfReadError> RemoveAnnotations(Func<PdfAnnotationInfo, bool> remove)
    {
        ArgumentNullException.ThrowIfNull(remove);
        return Guarded(() => PdfAnnotations.Remove(Session(), remove));
    }
}
