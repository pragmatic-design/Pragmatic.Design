using System.Globalization;
using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Forms;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Signing;

/// <summary>
///     What a revision of a document holds, in the terms changes are judged in: each page's content, resources and boxes; the
///     annotations that are not widgets; each field's value; the rest of the catalog; and the level the revision is certified at.
///     Widgets are judged through their fields, so drawing a filled field again is not an annotation changed.
/// </summary>
internal sealed class RevisionState
{
    private RevisionState(List<byte[]> pages, Dictionary<string, (int Page, byte[] Digest)> annotations,
        Dictionary<string, (bool Signed, bool Timestamp, byte[] Value)> fields, byte[] catalog, PdfCertification? certification)
    {
        Pages = pages;
        Annotations = annotations;
        Fields = fields;
        Catalog = catalog;
        Certification = certification;
    }

    /// <summary>Each page's digest, its annotations and its place in the page tree left out.</summary>
    public List<byte[]> Pages { get; }

    /// <summary>The annotations other than widgets, by identity: the object number, or the page and position of one written inline.</summary>
    public Dictionary<string, (int Page, byte[] Digest)> Annotations { get; }

    /// <summary>Each terminal field by full name: whether it is a signed signature field, whether its value is a document time-stamp, and the value's digest.</summary>
    public Dictionary<string, (bool Signed, bool Timestamp, byte[] Value)> Fields { get; }

    /// <summary>The catalog's digest, without the page tree, the form and the long-term validation data, which are judged apart or not at all.</summary>
    public byte[] Catalog { get; }

    /// <summary>The level the revision is certified at; null when it is not.</summary>
    public PdfCertification? Certification { get; }

    public static RevisionState Read(PdfDocumentReader reader)
    {
        var session = new PdfEditSession(reader);
        var fingerprint = new ObjectFingerprint(session);
        var pages = new List<byte[]>(session.Pages.Count);
        var annotations = new Dictionary<string, (int, byte[])>(StringComparer.Ordinal);
        for (var p = 0; p < session.Pages.Count; p++)
        {
            var page = session.Pages[p].Dictionary;
            pages.Add(fingerprint.Of(page, "Annots"));
            if (session.Get<PdfArray>(page, "Annots") is not { } annots)
                continue;
            for (var i = 0; i < annots.Count; i++)
            {
                if (session.Resolve(annots[i]) is not PdfDictionary annotation || session.Get<PdfName>(annotation, "Subtype")?.Value == "Widget")
                    continue;
                var identity = annots[i] is PdfIndirect indirect
                    ? indirect.Reference.Number.ToString(CultureInfo.InvariantCulture)
                    : string.Create(CultureInfo.InvariantCulture, $"{p + 1}:{i}");
                annotations.TryAdd(identity, (p + 1, fingerprint.Of(annotation)));
            }
        }

        var fields = new Dictionary<string, (bool, bool, byte[])>(StringComparer.Ordinal);
        foreach (var node in FormTree.Read(session).Nodes)
        {
            var value = (session.Lookup(node.Reference) as PdfDictionary)?["V"];
            var signature = node.Field.Type == PdfFieldType.Signature ? session.Resolve(value) as PdfDictionary : null;
            var timestamp = session.Get<PdfName>(signature, "SubFilter")?.Value == DocumentTimestampVerifier.SubFilter;
            // A signature's references point at the catalog (FieldMDP's /Data), which every later edit changes.
            fields.TryAdd(node.Field.Name, (signature is not null, timestamp, signature is not null ? fingerprint.Of(signature, "Reference") : fingerprint.Of(value)));
        }

        var catalog = fingerprint.Of(session.Catalog, "Pages", "AcroForm", "DSS");
        return new RevisionState(pages, annotations, fields, catalog, SignaturePermissions.DocumentCertification(session));
    }
}
