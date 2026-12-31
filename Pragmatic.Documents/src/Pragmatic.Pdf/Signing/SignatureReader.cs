using System.Security.Cryptography;
using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Forms;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Signing;

/// <summary>
///     The signatures of a file: each signed signature field's value, its byte range checked against the file's length and its
///     CMS against the bytes the range covers. A range that does not fit the file, or a value that is not a CMS, is a problem
///     reported on the signature. What the signature permits is read from its references, and what changed after it is judged
///     against that. A document time-stamp is checked as its token over the covered bytes. With trust options, the signer, or
///     the authority, is judged too, with the file's DSS read as part of the options.
/// </summary>
internal static class SignatureReader
{
    public static List<PdfSignature> Read(PdfDocumentReader reader, PdfTrustOptions? trust)
    {
        var session = new PdfEditSession(reader);
        var data = reader.Data;
        var signatures = new List<PdfSignature>();
        RevisionState? current = null;
        // The file's own validation data counts as if the caller had given it.
        var verifier = trust is null ? null : new TrustVerifier(DssData.Read(session).AddedTo(trust));
        foreach (var node in FormTree.Read(session).Nodes)
        {
            if (node.Field.Type != PdfFieldType.Signature || session.Get<PdfDictionary>(session.Lookup(node.Reference) as PdfDictionary, "V") is not { } value)
                continue;
            reader.Budget.CheckTime();
            var covers = false;
            CmsCheck check;
            var (certification, fieldLock) = SignaturePermissions.Read(session, value);
            var subFilter = session.Get<PdfName>(value, "SubFilter")?.Value ?? "";
            var documentTimestamp = subFilter == DocumentTimestampVerifier.SubFilter;
            List<PdfDocumentChange> changes = [];
            if (Range(session, session.Get<PdfArray>(value, "ByteRange"), data.Length) is { } range)
            {
                var first = data[..(int)range.FirstLength];
                var second = data.Slice((int)range.SecondStart, (int)range.SecondLength);
                covers = range.SecondStart + range.SecondLength == data.Length;
                // In an encrypted file the parser leaves a signature's /Contents plain, as the standard does (§7.6.2).
                byte[] DigestOf(HashAlgorithmName algorithm) => CmsOids.Hash(algorithm, first, second);
                check = session.Get<PdfString>(value, "Contents") is not { } cms ? CmsCheck.Failed("The signature dictionary has no /Contents string.")
                    : documentTimestamp ? DocumentTimestampVerifier.Verify(cms.Bytes, DigestOf)
                    : CmsVerifier.Verify(cms.Bytes, DigestOf);
                if (!covers)
                    changes = Changes(reader, (int)(range.SecondStart + range.SecondLength), fieldLock, current ??= RevisionState.Read(reader));
            }
            else
            {
                check = CmsCheck.Failed("The byte range is missing, or does not fit the file.");
            }

            signatures.Add(new PdfSignature
            {
                FieldName = node.Field.Name,
                SubFilter = subFilter,
                IsDocumentTimestamp = documentTimestamp,
                SignerName = Text(session, value, "Name"),
                Reason = Text(session, value, "Reason"),
                Location = Text(session, value, "Location"),
                Time = PdfDate.Parse(Text(session, value, "M")),
                CoversWholeDocument = covers,
                DigestMatches = check.DigestMatches,
                SignatureValid = check.SignatureValid,
                Signer = check.Signer,
                SigningTime = check.SigningTime,
                Timestamp = check.Timestamp,
                Problem = check.Problem,
                Certification = certification,
                FieldLock = fieldLock,
                Changes = changes,
                // A document time-stamp's token is its own value: its authority is judged now, not at the time it attests.
                Trust = verifier is not null && check.Signer is { } signer ? verifier.Judge(signer, check.Certificates, documentTimestamp ? null : check.Timestamp) : null,
            });
        }

        return signatures;
    }

    /// <summary>
    ///     The changes since the revision a signature covers, which ends where its byte range does. A range that ends inside an
    ///     update is one forbidden change, since nothing after the signing can be judged: the bytes there do not read as a file,
    ///     or read only once their objects are found by scanning, which recovers the later objects too.
    /// </summary>
    private static List<PdfDocumentChange> Changes(PdfDocumentReader reader, int signedLength, PdfFieldLock? fieldLock, RevisionState current)
    {
        PdfDocumentReader revision;
        try
        {
            revision = reader.Revision(signedLength);
        }
        catch (PdfReadException e)
        {
            return [Unjudged($"the signed revision cannot be read: {e.Message}")];
        }

        if (revision.WasRepaired && !reader.WasRepaired)
            return [Unjudged("the signed revision does not end where an update does")];
        return ChangeClassifier.Compare(RevisionState.Read(revision), current, fieldLock);
    }

    private static PdfDocumentChange Unjudged(string subject) => new() { Kind = PdfChangeKind.DocumentChanged, Subject = subject, Permitted = false };

    /// <summary>
    ///     The byte range, when it starts the file, has four whole numbers, and its two parts are in order within the file:
    ///     <c>[0 a b c]</c> with <c>0 ≤ a ≤ b</c> and <c>b + c ≤ length</c>.
    /// </summary>
    private static (long FirstLength, long SecondStart, long SecondLength)? Range(PdfEditSession session, PdfArray? range, long length)
    {
        if (range is not { Count: 4 })
            return null;
        Span<long> r = stackalloc long[4];
        for (var i = 0; i < 4; i++)
        {
            if (session.Resolve(range[i]) is not PdfNumber number || number.Value != Math.Floor(number.Value) || number.Value is < 0 or > int.MaxValue)
                return null;
            r[i] = (long)number.Value;
        }

        return r[0] == 0 && r[1] <= r[2] && r[2] + r[3] <= length ? (r[1], r[2], r[3]) : null;
    }

    private static string? Text(PdfEditSession session, PdfDictionary dictionary, string key)
        => session.Get<PdfString>(dictionary, key) is { } text ? PdfTextString.Decode(text.Bytes.Span) : null;
}
