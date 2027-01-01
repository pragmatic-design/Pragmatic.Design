using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Rendering;

namespace Pragmatic.Pdf.Redaction;

/// <summary>
///     The annotations a redaction removes: the marks, every annotation over an area (form fields' widgets included), and
///     on request attachments and annotations in hidden layers; then those that point at one removed (a reply, a pop-up),
///     since the rewrite would otherwise copy the removed one back with its text. A field left without widgets leaves the
///     form with its value, and an XFA form, whose data would keep every value, is removed whenever an area is applied.
/// </summary>
internal static class RedactionAnnotations
{
    public static (int Annotations, int Fields, HashSet<PdfReference> Removed) Remove(
        PdfEditSession session, IReadOnlyList<PdfRedactionArea> areas, PdfRedactionOptions options, OptionalContent? layers)
    {
        var removed = new HashSet<PdfReference>();
        var count = 0;
        var pages = new List<(PdfPageEntry Page, PdfArray Annots, bool[] Gone)>();
        for (var p = 0; p < session.Pages.Count; p++)
        {
            var page = session.Pages[p];
            if (session.Get<PdfArray>(page.Dictionary, "Annots") is not { } annots)
                continue;
            var gone = new bool[annots.Count];
            for (var a = 0; a < annots.Count; a++)
            {
                if (session.Resolve(annots[a]) is not PdfDictionary annotation || !Goes(session, annotation, p + 1, areas, options, layers))
                    continue;
                gone[a] = true;
                if (annots[a] is PdfIndirect indirect)
                    removed.Add(indirect.Reference);
            }

            pages.Add((page, annots, gone));
        }

        // What points at a removed annotation goes with it, until nothing more does.
        bool more;
        do
        {
            more = false;
            foreach (var (_, annots, gone) in pages)
            {
                for (var a = 0; a < annots.Count; a++)
                {
                    if (gone[a] || session.Resolve(annots[a]) is not PdfDictionary annotation)
                        continue;
                    if (Names(annotation, "IRT", removed) || Names(annotation, "Parent", removed) && session.Get<PdfName>(annotation, "Subtype")?.Value == "Popup")
                    {
                        gone[a] = more = true;
                        if (annots[a] is PdfIndirect indirect)
                            removed.Add(indirect.Reference);
                    }
                }
            }
        }
        while (more);

        foreach (var (page, annots, gone) in pages)
        {
            var kept = new PdfArray(annots.Count);
            for (var a = 0; a < annots.Count; a++)
            {
                if (gone[a])
                {
                    if (!(session.Resolve(annots[a]) is PdfDictionary annotation && RedactionMarks.IsMark(session, annotation)))
                        count++; // the marks are how the areas were given, not what they removed
                    continue;
                }

                kept.Add(WithoutPopup(session, annots[a], removed));
            }

            if (kept.Count == annots.Count && !Array.Exists(gone, g => g))
                continue;
            if (kept.Count > 0)
                page.Dictionary.Set("Annots", kept);
            else
                page.Dictionary.Remove("Annots");
            session.Changed(page);
        }

        var fields = Form(session, removed, areas.Count > 0);

        // Written as null, so nothing that still names one (a reset action's field list, the structure tree) brings it back.
        foreach (var reference in removed)
            session.Update.Set(reference, PdfNull.Instance);
        return (count, fields, removed);
    }

    private static bool Goes(PdfEditSession session, PdfDictionary annotation, int page, IReadOnlyList<PdfRedactionArea> areas, PdfRedactionOptions options, OptionalContent? layers)
    {
        var subtype = session.Get<PdfName>(annotation, "Subtype")?.Value;
        if (RedactionMarks.IsMark(session, annotation))
            return true;
        if (options.RemoveAttachments && subtype == "FileAttachment")
            return true;
        if (layers is not null && annotation["OC"] is { } group && layers.Hides(group))
            return true;
        if (session.Get<PdfArray>(annotation, "Rect") is not { Count: 4 } rect)
            return false;
        Span<double> v = stackalloc double[4];
        for (var i = 0; i < 4; i++)
            v[i] = session.Resolve(rect[i]) is PdfNumber n && double.IsFinite(n.Value) ? n.Value : 0;
        var bounds = PdfRectangle.FromCorners(v[0], v[1], v[2], v[3]);
        foreach (var area in areas)
        {
            if (area.Page == page && RedactionGeometry.Overlaps(area.Bounds, bounds))
                return true;
        }

        return false;
    }

    private static bool Names(PdfDictionary dictionary, string key, HashSet<PdfReference> references)
        => dictionary[key] is PdfIndirect indirect && references.Contains(indirect.Reference);

    /// <summary>An annotation kept, without its pop-up when that was removed, so the pop-up is not copied back.</summary>
    private static PdfObject WithoutPopup(PdfEditSession session, PdfObject entry, HashSet<PdfReference> removed)
    {
        if (session.Resolve(entry) is not PdfDictionary annotation || !Names(annotation, "Popup", removed))
            return entry;
        var copy = new PdfDictionary();
        foreach (var (key, value) in annotation.Entries)
        {
            if (key.Value != "Popup")
                copy.Set(key.Value, value);
        }

        if (entry is not PdfIndirect indirect)
            return copy;
        session.Update.Set(indirect.Reference, copy);
        return entry;
    }

    /// <summary>The form without the fields whose widgets all went, nor an XFA form; returns how many fields went.</summary>
    private static int Form(PdfEditSession session, HashSet<PdfReference> removed, bool applied)
    {
        var catalog = session.Catalog;
        if (session.Get<PdfDictionary>(catalog, "AcroForm") is not { } form || session.Get<PdfArray>(form, "Fields") is not { } fields)
            return 0;
        var gone = 0;
        var kept = Prune(session, fields, removed, ref gone);
        if (kept is null && !(applied && form["XFA"] is not null))
            return gone;

        var copy = new PdfDictionary();
        foreach (var (key, value) in form.Entries)
        {
            if (key.Value != "XFA")
                copy.Set(key.Value, value);
        }

        if (kept is not null)
        {
            copy.Set("Fields", kept);
            if (session.Get<PdfArray>(form, "CO") is { } order)
            {
                var keptOrder = new PdfArray(order.Count);
                for (var i = 0; i < order.Count; i++)
                {
                    if (!(order[i] is PdfIndirect entry && removed.Contains(entry.Reference)))
                        keptOrder.Add(order[i]);
                }

                copy.Set("CO", keptOrder);
            }
        }

        if (catalog["AcroForm"] is PdfIndirect indirect)
        {
            session.Update.Set(indirect.Reference, copy);
        }
        else
        {
            var newCatalog = new PdfDictionary();
            foreach (var (key, value) in catalog.Entries)
                newCatalog.Set(key.Value, value);
            session.ReplaceCatalog(newCatalog.Set("AcroForm", copy));
        }

        return gone;
    }

    /// <summary>The nodes of <paramref name="nodes" /> that keep a widget, as a new array; null when none changed.</summary>
    private static PdfArray? Prune(PdfEditSession session, PdfArray nodes, HashSet<PdfReference> removed, ref int gone)
    {
        var kept = new PdfArray(nodes.Count);
        var changed = false;
        for (var i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            if (node is PdfIndirect indirect && removed.Contains(indirect.Reference))
            {
                changed = true;
                if (session.Resolve(node) is PdfDictionary merged && merged["T"] is not null)
                    gone++; // a field and its only widget in one dictionary
                continue;
            }

            if (session.Resolve(node) is PdfDictionary field && session.Get<PdfArray>(field, "Kids") is { } kids
                && Prune(session, kids, removed, ref gone) is { } keptKids)
            {
                changed = true;
                if (keptKids.Count == 0)
                {
                    gone++;
                    if (node is PdfIndirect emptied)
                        removed.Add(emptied.Reference);
                    continue;
                }

                var copy = new PdfDictionary();
                foreach (var (key, value) in field.Entries)
                    copy.Set(key.Value, value);
                copy.Set("Kids", keptKids);
                if (node is PdfIndirect written)
                    session.Update.Set(written.Reference, copy);
                else
                    node = copy;
            }

            kept.Add(node);
        }

        return changed ? kept : null;
    }
}
