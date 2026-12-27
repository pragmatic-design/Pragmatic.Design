using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Editing;

/// <summary>
///     A page of a document being edited: the object it is written as, and its dictionary with what it inherited from the page
///     tree written in, so it stands alone wherever it moves. Edits replace the dictionary's entries, never the objects they
///     point at, which the original file still holds.
/// </summary>
internal sealed class PdfPageEntry(PdfReference reference, PdfDictionary dictionary)
{
    public PdfReference Reference { get; } = reference;

    public PdfDictionary Dictionary { get; } = dictionary;

    /// <summary>Whether an edit changed the dictionary, so an update has to write it.</summary>
    public bool Changed { get; set; }

    /// <summary>
    ///     A second page with this one's content under <paramref name="reference" />. Its annotations stay with this page: an
    ///     annotation belongs to one page, and a form field shown twice would be one field in two places.
    /// </summary>
    public PdfPageEntry Duplicate(PdfReference reference)
    {
        var copy = new PdfDictionary(Dictionary.Count);
        foreach (var (key, value) in Dictionary.Entries)
        {
            if (key.Value != "Annots")
                copy.Append(key, value);
        }

        return new PdfPageEntry(reference, copy) { Changed = true };
    }
}
