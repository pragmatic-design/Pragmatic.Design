using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Reading;

/// <summary>A page of a read document: its reference, its dictionary, and the attributes it inherits from the page tree.</summary>
internal sealed class PdfPage
{
    private readonly PdfDictionary _inherited;

    internal PdfPage(PdfReference reference, PdfDictionary dictionary, PdfDictionary inherited)
    {
        Reference = reference;
        Dictionary = dictionary;
        _inherited = inherited;
    }

    public PdfReference Reference { get; }

    public PdfDictionary Dictionary { get; }

    /// <summary>An attribute of the page, its own or inherited: Resources, MediaBox, CropBox, Rotate.</summary>
    public PdfObject? Attribute(string key) => Dictionary[key] ?? _inherited[key];

    /// <summary>The page dictionary with the inherited attributes written into it, as a page copied out of its tree needs.</summary>
    public PdfDictionary Flattened()
    {
        var copy = new PdfDictionary(Dictionary.Count + _inherited.Count);
        foreach (var (key, value) in Dictionary.Entries)
            copy.Append(key, value); // a parsed dictionary's keys are distinct
        foreach (var (key, value) in _inherited.Entries)
        {
            if (copy[key.Value] is null)
                copy.Append(key, value);
        }

        return copy;
    }
}
