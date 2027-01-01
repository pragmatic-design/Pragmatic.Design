using System.Text.RegularExpressions;
using Pragmatic.Pdf.Redaction;
using Pragmatic.Result;

namespace Pragmatic.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>
    ///     The areas of the pages where text, a pattern or a kind of personal data occurs, one per match: the box around the
    ///     characters it covers, in the page's default user space. Nothing is marked; pass them to
    ///     <see cref="MarkRedactions" />, after looking at them if need be.
    /// </summary>
    /// <param name="search">What to look for, and on which pages.</param>
    /// <returns>The areas, in page order, or the part of the file that could not be read.</returns>
    /// <exception cref="ArgumentException">
    ///     The search gives none, or more than one, of a text, a pattern and a preset; or its text is empty.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The search names a page the document lacks.</exception>
    public Result<IReadOnlyList<PdfRedactionArea>, PdfReadError> FindRedactions(PdfRedactionSearch search)
    {
        ArgumentNullException.ThrowIfNull(search);
        var given = (search.Text is null ? 0 : 1) + (search.Pattern is null ? 0 : 1) + (search.Preset is null ? 0 : 1);
        if (given != 1)
            throw new ArgumentException("A search gives exactly one of a text, a pattern and a preset.", nameof(search));
        if (search.Text is { Length: 0 })
            throw new ArgumentException("The text to find is empty.", nameof(search));
        foreach (var page in search.Pages ?? [])
            CheckPage(page);

        var pattern = search.Pattern
            ?? (search.Preset is { } preset
                ? RedactionPresets.Pattern(preset)
                : new Regex(Regex.Escape(search.Text!), RegexOptions.CultureInvariant | (search.IgnoreCase ? RegexOptions.IgnoreCase : RegexOptions.None)));
        var pages = search.Pages ?? Enumerable.Range(1, PageCount).ToArray();
        var areas = new List<PdfRedactionArea>();
        foreach (var page in pages)
        {
            var text = ExtractPageText(page);
            if (text.TryGetError(out var error))
                return error;
            RedactionSearch.Find(text.Value, pattern, search.Preset, search, areas);
        }

        return areas;
    }

    /// <summary>
    ///     Marks areas to redact as redaction annotations, which show where content will go and which other tools can apply
    ///     too. Nothing is removed until <see cref="ApplyRedactions" />.
    /// </summary>
    /// <param name="areas">The areas, in each page's default user space.</param>
    /// <returns>Nothing, or the part of the file that could not be read; the document is then as it was.</returns>
    /// <exception cref="ArgumentException">An area has no size, or a side that is not a finite number.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An area names a page the document lacks.</exception>
    public VoidResult<PdfReadError> MarkRedactions(IReadOnlyList<PdfRedactionArea> areas)
    {
        ArgumentNullException.ThrowIfNull(areas);
        return Guarded(() => RedactionMarks.Add(Session(), areas));
    }

    /// <summary>
    ///     Removes what lies under the redaction marks, this library's or another tool's, from the file and not only from view:
    ///     glyphs an area covers more than a fifth of, with what the text says about them (replacement text, alternate
    ///     descriptions); the pixels of images under an area, overwritten and the image written again; paths inside an area,
    ///     and the parts of those crossing one; annotations and form fields over an area. Forms drawn on other pages as well are
    ///     copied, so those pages keep theirs. Each area is then filled, and given its text. The document is written again as
    ///     a new file, then read back: anything still under an area fails the redaction and leaves the document as it was.
    /// </summary>
    /// <remarks>
    ///     The result is a file this library wrote, so a later <see cref="SaveIncremental()" /> is refused: an update appended to
    ///     it would have nothing to keep. An encrypted document is written without its encryption; give
    ///     <see cref="PdfSaveOptions.Encryption" /> to <see cref="Save(PdfSaveOptions?)" /> to encrypt it again.
    /// </remarks>
    /// <param name="options">What to remove besides the areas' content; nothing when null.</param>
    /// <returns>What was removed, or why nothing was.</returns>
    /// <exception cref="InvalidOperationException">The document is encrypted and its permissions do not allow removing the encryption.</exception>
    public Result<PdfRedactionReport, PdfRedactionError> ApplyRedactions(PdfRedactionOptions? options = null)
    {
        options ??= new PdfRedactionOptions();
        if (IsEncrypted && !CanRemoveEncryption)
            throw new InvalidOperationException("The document is encrypted and its permissions do not allow writing it again without its encryption, which a redaction does.");

        var applied = Guarded(() =>
        {
            var (file, report, areas) = RedactionApplier.Apply(Current(), options);
            var readBack = Pdf.Reading.PdfDocumentReader.Open(file, budget: new Pdf.Reading.PdfReadBudget(_options.Limits));
            return (File: file, Report: report, Leftovers: RedactionVerifier.Check(readBack, areas, options.RemoveHiddenLayers));
        });
        if (applied.TryGetError(out var error))
            return new PdfRedactionError { Reason = error.Reason };
        var (bytes, result, leftovers) = applied.Value;
        if (leftovers.Count > 0)
            return new PdfRedactionError { Reason = $"The redacted file, read back, still holds {leftovers.Count} things inside the areas.", Leftovers = leftovers };
        Rebase(bytes);
        return result;
    }
}
