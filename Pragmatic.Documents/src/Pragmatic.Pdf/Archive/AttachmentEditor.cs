using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Forms;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Pdf.Archive;

/// <summary>
///     The files embedded in an opened document: listed and read back, and added. An added file joins the catalog's
///     <c>/Names /EmbeddedFiles</c> tree, written again as one node holding the entries already there, and its
///     <c>/AF</c> array of associated files.
/// </summary>
internal static class AttachmentEditor
{
    private const int MaxTreeDepth = 32;

    /// <summary>The embedded files in name order, their content decoded; an entry that names no file stream is skipped.</summary>
    public static List<PdfAttachment> Read(PdfEditSession session)
    {
        var result = new List<PdfAttachment>();
        foreach (var (_, value) in Entries(session))
        {
            if (session.Resolve(value) is not PdfDictionary specification)
                continue;
            var files = session.Get<PdfDictionary>(specification, "EF");
            if (session.Resolve(files?["UF"] ?? files?["F"]) is not PdfStream stream)
                continue;
            var name = session.Get<PdfString>(specification, "UF") ?? session.Get<PdfString>(specification, "F");
            var parameters = session.Get<PdfDictionary>(stream, "Params");
            result.Add(new PdfAttachment
            {
                FileName = name is null ? "" : PdfTextString.Decode(name.Bytes.Span),
                Content = stream.Decode().ToArray(),
                MimeType = session.Get<PdfName>(stream, "Subtype")?.Value ?? "application/octet-stream",
                Description = session.Get<PdfString>(specification, "Desc") is { } description ? PdfTextString.Decode(description.Bytes.Span) : null,
                Relationship = Enum.TryParse<PdfAttachmentRelationship>(session.Get<PdfName>(specification, "AFRelationship")?.Value, out var relationship)
                    && Enum.IsDefined(relationship) ? relationship : PdfAttachmentRelationship.Unspecified,
                Modified = session.Get<PdfString>(parameters, "ModDate") is { } date ? PdfDate.Parse(PdfTextString.Decode(date.Bytes.Span)) : null,
            });
        }

        return result;
    }

    /// <summary>Adds the files, keeping those already embedded; a file of a name already taken replaces it in the tree.</summary>
    public static void Add(PdfEditSession session, IReadOnlyList<PdfAttachment> attachments, DateTimeOffset now)
    {
        if (session.Reader.Trailer["Root"] is not PdfIndirect)
            throw new PdfReadException("The trailer names no catalog object, so the catalog cannot be written again.");
        var entries = new Dictionary<string, (byte[] Key, PdfObject Value)>(StringComparer.Ordinal);
        foreach (var (key, value) in Entries(session))
            entries[Convert.ToHexString(key)] = (key, value);
        // Everything is read before anything is written, so a read that fails leaves the document as it was.
        var catalog = FormObjects.Copy(session.Catalog);
        var names = session.Get<PdfDictionary>(catalog, "Names") is { } existingNames ? FormObjects.Copy(existingNames) : new PdfDictionary();
        var associated = new PdfArray();
        if (session.Get<PdfArray>(catalog, "AF") is { } existing)
        {
            for (var i = 0; i < existing.Count; i++)
                associated.Add(existing[i]);
        }

        foreach (var attachment in attachments)
        {
            var specification = EmbeddedFiles.WriteSpecification(session.Update, attachment, attachment.Modified ?? now, PdfCompression.Flate);
            var key = EmbeddedFiles.Key(attachment.FileName);
            entries[Convert.ToHexString(key)] = (key, new PdfIndirect(specification));
            associated.Add(specification);
        }

        var tree = session.Update.Add(EmbeddedFiles.NameTree(entries.Values));

        // The /Names dictionary is written in place when it is an object of its own, otherwise inside the catalog copy.
        names.Set("EmbeddedFiles", tree);
        if (catalog["Names"] is PdfIndirect indirect)
            session.Update.Set(indirect.Reference, names);
        else
            catalog.Set("Names", names);
        catalog.Set("AF", associated);
        session.ReplaceCatalog(catalog);
    }

    /// <summary>The name tree's leaves, in tree order: the key's bytes and the value as the tree holds it.</summary>
    private static List<(byte[] Key, PdfObject Value)> Entries(PdfEditSession session)
    {
        var entries = new List<(byte[] Key, PdfObject Value)>();
        if (session.Get<PdfDictionary>(session.Catalog, "Names") is { } names && session.Get<PdfDictionary>(names, "EmbeddedFiles") is { } tree)
        {
            HashSet<int> visited = names["EmbeddedFiles"] is PdfIndirect root ? [root.Reference.Number] : [];
            Walk(session, tree, 0, visited, entries);
        }
        return entries;
    }

    private static void Walk(PdfEditSession session, PdfDictionary node, int depth, HashSet<int> visited, List<(byte[] Key, PdfObject Value)> entries)
    {
        // A cyclic or shared kid is visited once and a deep tree stops: a hostile tree costs its size, never more.
        if (depth > MaxTreeDepth)
            return;
        session.Reader.Budget.CheckTime();
        if (session.Get<PdfArray>(node, "Names") is { } leaves)
        {
            for (var i = 0; i + 1 < leaves.Count; i += 2)
            {
                if (session.Resolve(leaves[i]) is PdfString key)
                    entries.Add((key.Bytes.ToArray(), leaves[i + 1]));
            }
        }

        if (session.Get<PdfArray>(node, "Kids") is not { } kids)
            return;
        for (var i = 0; i < kids.Count; i++)
        {
            if (kids[i] is PdfIndirect reference && !visited.Add(reference.Reference.Number))
                continue;
            if (session.Resolve(kids[i]) is PdfDictionary kid)
                Walk(session, kid, depth + 1, visited, entries);
        }
    }
}
