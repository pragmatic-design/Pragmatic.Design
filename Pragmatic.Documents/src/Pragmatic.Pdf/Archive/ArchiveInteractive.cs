using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Pdf.Archive;

/// <summary>
///     What a PDF/A-2 conversion changes in a file's interactive parts (ISO 19005-2 §6.3, §6.4.1, §6.6): annotations set to
///     print and shown, their appearances down to the normal one, the actions PDF/A forbids removed with the additional
///     actions and the document scripts, an XFA form and the form's request to regenerate appearances dropped. An annotation
///     of a kind PDF/A forbids, or one with no appearance to show, cannot be fixed and is named.
/// </summary>
internal sealed class ArchiveInteractive(PdfDocumentReader reader, List<string> changed, List<string> blocked)
{
    private const int Invisible = 1;
    private const int Hidden = 2;
    private const int Print = 4;
    private const int NoView = 32;
    private const int ToggleNoView = 256;

    private static readonly HashSet<string> ForbiddenActions =
        ["Launch", "Sound", "Movie", "ResetForm", "ImportData", "Hide", "SetOCGState", "Rendition", "Trans", "GoTo3DView", "JavaScript"];

    private static readonly HashSet<string> ForbiddenAnnotations = ["3D", "Sound", "Screen", "Movie"];

    private static readonly HashSet<string> AllowedNamedActions = ["NextPage", "PrevPage", "FirstPage", "LastPage"];

    public void Inspect()
    {
        for (var i = 0; i < reader.Pages.Count; i++)
        {
            if (reader.Resolve(reader.Pages[i].Flattened()["Annots"]) is not PdfArray annotations)
                continue;
            for (var a = 0; a < annotations.Count; a++)
            {
                if (reader.Resolve(annotations[a]) is not PdfDictionary annotation)
                    continue;
                var subtype = reader.Get<PdfName>(annotation, "Subtype")?.Value ?? "(none)";
                var where = annotations[a] is PdfIndirect r ? $"object {r.Reference.Number}, page {i + 1}" : $"page {i + 1}";
                if (ForbiddenAnnotations.Contains(subtype))
                    blocked.Add($"The {subtype} annotation ({where}) is of a kind PDF/A forbids.");
                else if (subtype is not ("Popup" or "Link") && !ZeroSized(annotation) && reader.Get<PdfDictionary>(annotation, "AP")?["N"] is null)
                    blocked.Add($"The {subtype} annotation ({where}) has no appearance: PDF/A asks each to carry the one it is shown with.");
            }
        }
    }

    public void Fix(PdfDictionary catalog, IReadOnlyList<(PdfDictionary Source, PdfDictionary Copy)> pages, PdfObjectCopier copier)
    {
        if (catalog.Remove("AA"))
            changed.Add("Removed the document's additional actions, which PDF/A forbids.");
        if (Forbidden(reader.Resolve(reader.Catalog["OpenAction"])) is { } open)
        {
            catalog.Remove("OpenAction");
            changed.Add($"Removed the {open} action the document ran on opening, a kind PDF/A forbids.");
        }

        if (Editable(reader.Catalog["Names"], catalog["Names"], copier) is PdfDictionary names && names.Remove("JavaScript"))
            changed.Add("Removed the document's scripts, which PDF/A forbids.");
        if (Editable(reader.Catalog["AcroForm"], catalog["AcroForm"], copier) is PdfDictionary form)
        {
            if (form.Remove("XFA"))
                changed.Add("Removed the XFA form, which PDF/A forbids; the AcroForm fields remain.");
            if (form.Remove("NeedAppearances"))
                changed.Add("Removed the form's request to regenerate appearances: PDF/A shows the ones the file carries.");
        }

        var shown = 0;
        var actions = 0;
        var appearances = 0;
        foreach (var (source, copy) in pages)
        {
            if (copy.Remove("AA"))
                actions++;
            var sourceList = reader.Resolve(source["Annots"]) as PdfArray;
            if (sourceList is null || Editable(source["Annots"], copy["Annots"], copier) is not PdfArray list)
                continue;
            for (var i = 0; i < list.Count && i < sourceList.Count; i++)
            {
                if (Editable(sourceList[i], list[i], copier) is not PdfDictionary annotation)
                    continue;
                var flags = (int)(reader.Resolve(annotation["F"]) is PdfNumber f ? f.Value : 0);
                var wanted = (flags | Print) & ~(Invisible | Hidden | NoView | ToggleNoView);
                if (reader.Get<PdfName>(annotation, "Subtype")?.Value != "Popup" && wanted != flags)
                {
                    annotation.Set("F", wanted);
                    shown++;
                }

                if (annotation.Remove("AA"))
                    actions++;
                if (Forbidden(reader.Resolve(annotation["A"])) is not null && annotation.Remove("A"))
                    actions++;
                if (Editable(Source(sourceList[i], "AP"), annotation["AP"], copier) is PdfDictionary appearance && (appearance.Remove("R") | appearance.Remove("D")))
                    appearances++;
            }
        }

        if (shown > 0)
            changed.Add($"Set {shown} annotation(s) to print and to show: PDF/A asks each to print as it is seen.");
        if (actions > 0)
            changed.Add($"Removed {actions} additional or forbidden action(s) from pages and annotations.");
        if (appearances > 0)
            changed.Add($"Kept only the normal appearance of {appearances} annotation(s): PDF/A allows no rollover or down appearance.");
    }

    /// <summary>The kind of a forbidden action, or null for an action PDF/A allows or no action.</summary>
    private string? Forbidden(PdfObject? action)
    {
        if (action is not PdfDictionary dictionary || reader.Get<PdfName>(dictionary, "S")?.Value is not { } kind)
            return null;
        if (ForbiddenActions.Contains(kind))
            return kind;
        return kind == "Named" && !AllowedNamedActions.Contains(reader.Get<PdfName>(dictionary, "N")?.Value ?? "") ? "Named" : null;
    }

    /// <summary>The source value at a key of an annotation given as its copy's source entry, for the indirect case.</summary>
    private PdfObject? Source(PdfObject sourceAnnotation, string key) => (reader.Resolve(sourceAnnotation) as PdfDictionary)?[key];

    /// <summary>
    ///     The copy to change of a value: the clone of the object it refers to when the source holds a reference, the copy
    ///     itself when the value is direct.
    /// </summary>
    private PdfObject? Editable(PdfObject? source, PdfObject? copy, PdfObjectCopier copier)
        => source is PdfIndirect indirect ? copier.Clone(reader, indirect.Reference) : copy;

    private bool ZeroSized(PdfDictionary annotation)
        => reader.Get<PdfArray>(annotation, "Rect") is { Count: 4 } rect
           && reader.Resolve(rect[0]) is PdfNumber x0 && reader.Resolve(rect[2]) is PdfNumber x1
           && reader.Resolve(rect[1]) is PdfNumber y0 && reader.Resolve(rect[3]) is PdfNumber y1
           && x0.Value == x1.Value && y0.Value == y1.Value;
}
