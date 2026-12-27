using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Forms;

/// <summary>Copies the form edits make of the file's dictionaries, so the originals, which other objects may share, stay as they were.</summary>
internal static class FormObjects
{
    /// <summary>A shallow copy: the same values under the same keys; an empty dictionary for none.</summary>
    public static PdfDictionary Copy(PdfDictionary? source)
    {
        if (source is null)
            return new PdfDictionary();
        var copy = new PdfDictionary(source.Count);
        foreach (var (key, value) in source.Entries)
            copy.Append(key, value);
        return copy;
    }
}
