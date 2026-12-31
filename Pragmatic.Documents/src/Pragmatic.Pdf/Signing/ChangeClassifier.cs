using System.Globalization;

namespace Pragmatic.Pdf.Signing;

/// <summary>
///     The changes between the revision a signature covers and the document as it is, each judged against the permissions in
///     force: the level the signed revision is certified at (ISO 32000-1 Table 254) and the fields the signature locks. A level
///     of 1 permits nothing; 2 permits filling fields and signing; 3 also annotations. A locked field may not change at any
///     level. With neither, every change is permitted, and still listed. A document time-stamp added is permitted at every level,
///     and validation data (the DSS) is not a change.
/// </summary>
internal static class ChangeClassifier
{
    public static List<PdfDocumentChange> Compare(RevisionState signed, RevisionState current, PdfFieldLock? fieldLock)
    {
        var level = signed.Certification;
        var changes = new List<PdfDocumentChange>();

        foreach (var (name, now) in current.Fields)
        {
            // ISO 32000-2 §12.8.2.2.2: a document time-stamp, like validation data, is permitted whatever the certification.
            if (!signed.Fields.ContainsKey(name) && now.Timestamp)
                changes.Add(Change(PdfChangeKind.TimestampAdded, name, permitted: true));
            else if (!signed.Fields.TryGetValue(name, out var before))
                changes.Add(Field(now.Signed ? PdfChangeKind.SignatureAdded : PdfChangeKind.FieldAdded, name, level, fieldLock));
            else if (!before.Value.AsSpan().SequenceEqual(now.Value))
                changes.Add(Field(now.Signed && !before.Signed ? PdfChangeKind.SignatureAdded : PdfChangeKind.FieldFilled, name, level, fieldLock));
        }

        foreach (var (name, _) in signed.Fields)
        {
            if (!current.Fields.ContainsKey(name))
                changes.Add(Field(PdfChangeKind.FieldRemoved, name, level, fieldLock));
        }

        var annotationsPermitted = level is null or PdfCertification.FormFillingAndAnnotations;
        foreach (var (identity, now) in current.Annotations)
        {
            if (!signed.Annotations.TryGetValue(identity, out var before))
                changes.Add(Change(PdfChangeKind.AnnotationAdded, Page(now.Page), annotationsPermitted));
            else if (!before.Digest.AsSpan().SequenceEqual(now.Digest))
                changes.Add(Change(PdfChangeKind.AnnotationChanged, Page(now.Page), annotationsPermitted));
        }

        foreach (var (identity, before) in signed.Annotations)
        {
            if (!current.Annotations.ContainsKey(identity))
                changes.Add(Change(PdfChangeKind.AnnotationRemoved, Page(before.Page), annotationsPermitted));
        }

        var shared = Math.Min(signed.Pages.Count, current.Pages.Count);
        for (var p = 0; p < shared; p++)
        {
            if (!signed.Pages[p].AsSpan().SequenceEqual(current.Pages[p]))
                changes.Add(Change(PdfChangeKind.PageChanged, Page(p + 1), level is null));
        }

        for (var p = shared; p < current.Pages.Count; p++)
            changes.Add(Change(PdfChangeKind.PageAdded, Page(p + 1), level is null));
        for (var p = shared; p < signed.Pages.Count; p++)
            changes.Add(Change(PdfChangeKind.PageRemoved, Page(p + 1), level is null));

        if (!signed.Catalog.AsSpan().SequenceEqual(current.Catalog))
            changes.Add(Change(PdfChangeKind.DocumentChanged, "catalog", level is null));
        return changes;
    }

    /// <summary>
    ///     A field's change: a value filled or a signature added from level 2, a field added or removed only without a
    ///     certification; never one the signature locks. A field added is not one the lock could name when it was signed.
    /// </summary>
    private static PdfDocumentChange Field(PdfChangeKind kind, string name, PdfCertification? level, PdfFieldLock? fieldLock)
    {
        var locked = kind != PdfChangeKind.FieldAdded && fieldLock?.Locks(name) == true;
        var permitted = kind is PdfChangeKind.FieldFilled or PdfChangeKind.SignatureAdded
            ? level != PdfCertification.NoChanges
            : level is null;
        return Change(kind, name, permitted && !locked);
    }

    private static PdfDocumentChange Change(PdfChangeKind kind, string subject, bool permitted) => new() { Kind = kind, Subject = subject, Permitted = permitted };

    private static string Page(int number) => string.Create(CultureInfo.InvariantCulture, $"page {number}");
}
