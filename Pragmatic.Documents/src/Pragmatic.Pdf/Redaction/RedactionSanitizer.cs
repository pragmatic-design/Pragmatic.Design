using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Redaction;

/// <summary>
///     What <see cref="PdfRedactionOptions" /> removes beyond the areas, in the catalog, the pages and the annotations: the
///     metadata and private data of the pages (the document's own goes in the rewrite); document-level JavaScript, actions
///     that run it on opening, and additional actions everywhere; embedded files and associated files. Hidden layers and file
///     attachment annotations go with the content and the annotations.
/// </summary>
internal static class RedactionSanitizer
{
    public static void Apply(PdfEditSession session, PdfRedactionOptions options)
    {
        if (!options.RemoveMetadata && !options.RemoveJavaScript && !options.RemoveAttachments)
            return;
        Catalog(session, options);
        foreach (var page in session.Pages)
        {
            var changed = false;
            if (options.RemoveMetadata)
                changed |= page.Dictionary.Remove("Metadata") | page.Dictionary.Remove("PieceInfo");
            if (options.RemoveJavaScript)
                changed |= page.Dictionary.Remove("AA");
            if (options.RemoveAttachments)
                changed |= page.Dictionary.Remove("AF");
            if (changed)
                session.Changed(page);
            if (options.RemoveJavaScript)
                Annotations(session, page);
        }
    }

    private static void Catalog(PdfEditSession session, PdfRedactionOptions options)
    {
        var current = session.Catalog;
        var catalog = new PdfDictionary(current.Count);
        foreach (var (key, value) in current.Entries)
            catalog.Append(key, value);
        var changed = false;
        if (options.RemoveMetadata)
            changed |= catalog.Remove("PieceInfo");
        if (options.RemoveJavaScript)
        {
            changed |= catalog.Remove("AA");
            if (session.Get<PdfDictionary>(catalog, "OpenAction") is { } action && RunsJavaScript(session, action))
                changed |= catalog.Remove("OpenAction");
        }

        if (options.RemoveAttachments)
            changed |= catalog.Remove("AF");
        if (session.Get<PdfDictionary>(catalog, "Names") is { } names)
        {
            var kept = new PdfDictionary();
            foreach (var (key, value) in names.Entries)
            {
                if (!(options.RemoveJavaScript && key.Value == "JavaScript") && !(options.RemoveAttachments && key.Value == "EmbeddedFiles"))
                    kept.Set(key.Value, value);
            }

            if (kept.Count != names.Count)
            {
                catalog.Set("Names", kept);
                changed = true;
            }
        }

        if (changed)
            session.ReplaceCatalog(catalog);
    }

    /// <summary>Each annotation of the page without additional actions, and without an action that runs JavaScript.</summary>
    private static void Annotations(PdfEditSession session, PdfPageEntry page)
    {
        if (session.Get<PdfArray>(page.Dictionary, "Annots") is not { } annots)
            return;
        for (var i = 0; i < annots.Count; i++)
        {
            if (annots[i] is not PdfIndirect indirect || session.Resolve(annots[i]) is not PdfDictionary annotation)
                continue;
            var script = session.Get<PdfDictionary>(annotation, "A") is { } action && RunsJavaScript(session, action);
            if (!script && annotation["AA"] is null)
                continue;
            var copy = new PdfDictionary();
            foreach (var (key, value) in annotation.Entries)
            {
                if (key.Value != "AA" && !(script && key.Value == "A"))
                    copy.Set(key.Value, value);
            }

            session.Update.Set(indirect.Reference, copy);
        }
    }

    /// <summary>Whether an action, or one it chains to with <c>/Next</c>, runs JavaScript.</summary>
    private static bool RunsJavaScript(PdfEditSession session, PdfDictionary action)
    {
        var seen = new HashSet<PdfDictionary>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<PdfDictionary>();
        pending.Push(action);
        while (pending.Count > 0 && seen.Count < 256)
        {
            var current = pending.Pop();
            if (!seen.Add(current))
                continue;
            if (session.Get<PdfName>(current, "S")?.Value == "JavaScript")
                return true;
            switch (session.Resolve(current["Next"]))
            {
                case PdfDictionary next:
                    pending.Push(next);
                    break;
                case PdfArray chain:
                    for (var i = 0; i < chain.Count; i++)
                    {
                        if (session.Resolve(chain[i]) is PdfDictionary item)
                            pending.Push(item);
                    }

                    break;
            }
        }

        return false;
    }
}
