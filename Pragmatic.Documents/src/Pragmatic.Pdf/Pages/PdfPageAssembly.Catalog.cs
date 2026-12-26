using System.Text;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Pdf.Pages;

/// <summary>What a built document takes from its sources' catalogs: named destinations, outlines and form fields.</summary>
internal static partial class PdfPageAssembly
{
    /// <summary>Named destinations, from /Dests and the /Names tree, kept when their page was copied; a name already taken stays with the earlier document.</summary>
    private static void CopyDestinations(PdfDocumentWriter writer, PdfObjectCopier copier, List<PdfDocumentReader> sources)
    {
        var dests = new PdfDictionary();
        foreach (var reader in sources)
        {
            if (reader.Get<PdfDictionary>(reader.Catalog, "Dests") is { } plain)
            {
                foreach (var (name, value) in plain.Entries)
                    Keep(reader, name.Value, value);
            }

            if (reader.Get<PdfDictionary>(reader.Catalog, "Names") is { } names && reader.Get<PdfDictionary>(names, "Dests") is { } tree)
                WalkNameTree(reader, tree, 0, Keep);
        }

        if (dests.Count > 0)
            writer.Catalog.Set("Dests", writer.File.Write(dests));

        void Keep(PdfDocumentReader reader, string name, PdfObject value)
        {
            if (dests[name] is not null)
                return;
            var resolved = reader.Resolve(value);
            var array = resolved as PdfArray ?? (resolved is PdfDictionary d ? reader.Get<PdfArray>(d, "D") : null);
            if (array is null || array.Count == 0 || array[0] is not PdfIndirect page || !copier.IsMapped(reader, page.Reference))
                return;
            dests.Set(name, copier.Copy(reader, array));
        }
    }

    /// <summary>Visits a name tree's leaves in order: the key as Latin-1 (lossless for the bytes) and the unresolved value.</summary>
    private static void WalkNameTree(PdfDocumentReader reader, PdfDictionary node, int depth, Action<PdfDocumentReader, string, PdfObject> visit)
    {
        // A malformed or cyclic tree stops here instead of overflowing the stack.
        if (depth > 32)
            return;
        if (reader.Get<PdfArray>(node, "Names") is { } names)
        {
            for (var i = 0; i + 1 < names.Count; i += 2)
            {
                if (reader.Resolve(names[i]) is PdfString name)
                    visit(reader, Encoding.Latin1.GetString(name.Bytes.Span), names[i + 1]);
            }
        }

        if (reader.Get<PdfArray>(node, "Kids") is { } kids)
        {
            for (var i = 0; i < kids.Count; i++)
            {
                if (reader.Resolve(kids[i]) is PdfDictionary kid)
                    WalkNameTree(reader, kid, depth + 1, visit);
            }
        }
    }

    /// <summary>One outline from the sources' outlines: their top-level items in sequence under a new root.</summary>
    private static void JoinOutlines(PdfDocumentWriter writer, PdfObjectCopier copier, List<PdfDocumentReader> sources)
    {
        var items = new List<(PdfDocumentReader Reader, PdfReference Item)>();
        var count = 0;
        foreach (var reader in sources)
        {
            if (reader.Get<PdfDictionary>(reader.Catalog, "Outlines") is not { } outlines)
                continue;
            if (reader.Get<PdfNumber>(outlines, "Count") is { } c && c.Value > 0)
                count += (int)c.Value;
            var item = outlines["First"] as PdfIndirect;
            var seen = new HashSet<int>();
            while (item is not null && seen.Add(item.Reference.Number))
            {
                items.Add((reader, item.Reference));
                copier.Reference(reader, item.Reference);
                item = (reader.Resolve(item) as PdfDictionary)?["Next"] as PdfIndirect;
            }
        }

        if (items.Count == 0)
            return;
        // Allocated only now: an object allocated for a document without outlines would never be written.
        var root = writer.File.Allocate();
        copier.Drain();
        for (var i = 0; i < items.Count; i++)
        {
            if (copier.Clone(items[i].Reader, items[i].Item) is not PdfDictionary clone)
                continue;
            clone.Set("Parent", root);
            clone.Remove("Prev");
            clone.Remove("Next");
            if (i > 0)
                clone.Set("Prev", copier.Reference(items[i - 1].Reader, items[i - 1].Item));
            if (i + 1 < items.Count)
                clone.Set("Next", copier.Reference(items[i + 1].Reader, items[i + 1].Item));
        }

        writer.File.Write(root, new PdfDictionary()
            .Set("Type", "Outlines")
            .Set("First", copier.Reference(items[0].Reader, items[0].Item))
            .Set("Last", copier.Reference(items[^1].Reader, items[^1].Item))
            .Set("Count", count));
        writer.Catalog.Set("Outlines", root);
    }

    /// <summary>The interactive forms' fields, all of them, under the first form's resources and defaults. Fields of the same name are not merged.</summary>
    private static void JoinForms(PdfDocumentWriter writer, PdfObjectCopier copier, List<PdfDocumentReader> sources)
    {
        PdfDictionary? form = null;
        var fields = new PdfArray();
        foreach (var reader in sources)
        {
            if (reader.Get<PdfDictionary>(reader.Catalog, "AcroForm") is not { } acroForm)
                continue;
            if (form is null)
            {
                form = new PdfDictionary();
                foreach (var key in FormDefaults)
                {
                    if (acroForm[key] is { } value)
                        form.Set(key, copier.Copy(reader, value));
                }
            }

            if (reader.Get<PdfArray>(acroForm, "Fields") is not { } sourceFields)
                continue;
            for (var i = 0; i < sourceFields.Count; i++)
            {
                // A field whose widget is on a page left out would drag that page in.
                if (sourceFields[i] is PdfIndirect field && FieldIsOnCopiedPage(reader, copier, field.Reference, 0))
                    fields.Add(copier.Copy(reader, sourceFields[i]));
            }
        }

        if (form is null || fields.Count == 0)
            return;
        form.Set("Fields", fields);
        writer.Catalog.Set("AcroForm", writer.File.Write(form));
    }

    private static bool FieldIsOnCopiedPage(PdfDocumentReader reader, PdfObjectCopier copier, PdfReference field, int depth)
    {
        if (depth > 32 || reader.GetObject(field) is not PdfDictionary dictionary)
            return false;
        if (dictionary["P"] is PdfIndirect page)
            return copier.IsMapped(reader, page.Reference);
        if (reader.Get<PdfArray>(dictionary, "Kids") is not { } kids)
            return true; // a field with no widget of its own carries no page
        for (var i = 0; i < kids.Count; i++)
        {
            if (kids[i] is PdfIndirect kid && FieldIsOnCopiedPage(reader, copier, kid.Reference, depth + 1))
                return true;
        }

        return false;
    }

    private static readonly string[] FormDefaults = ["DR", "DA", "Q", "NeedAppearances"];
}
