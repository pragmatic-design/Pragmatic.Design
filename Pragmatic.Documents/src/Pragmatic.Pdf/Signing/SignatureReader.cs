using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Forms;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Signing;

/// <summary>
///     The signatures of a file: each signed signature field's value, its byte range checked against the file's length and its
///     CMS against the bytes the range covers. A range that does not fit the file, or a value that is not a CMS, is a problem
///     reported on the signature.
/// </summary>
internal static class SignatureReader
{
    public static List<PdfSignature> Read(PdfDocumentReader reader)
    {
        var session = new PdfEditSession(reader);
        var data = reader.Data;
        var signatures = new List<PdfSignature>();
        foreach (var node in FormTree.Read(session).Nodes)
        {
            if (node.Field.Type != PdfFieldType.Signature || session.Get<PdfDictionary>(session.Lookup(node.Reference) as PdfDictionary, "V") is not { } value)
                continue;
            reader.Budget.CheckTime();
            var covers = false;
            CmsCheck check;
            if (Range(session, session.Get<PdfArray>(value, "ByteRange"), data.Length) is { } range)
            {
                var first = data[..(int)range.FirstLength];
                var second = data.Slice((int)range.SecondStart, (int)range.SecondLength);
                covers = range.SecondStart + range.SecondLength == data.Length;
                // In an encrypted file the parser leaves a signature's /Contents plain, as the standard does (§7.6.2).
                check = session.Get<PdfString>(value, "Contents") is { } cms
                    ? CmsVerifier.Verify(cms.Bytes, algorithm => CmsOids.Hash(algorithm, first, second))
                    : CmsCheck.Failed("The signature dictionary has no /Contents string.");
            }
            else
            {
                check = CmsCheck.Failed("The byte range is missing, or does not fit the file.");
            }

            signatures.Add(new PdfSignature
            {
                FieldName = node.Field.Name,
                SubFilter = session.Get<PdfName>(value, "SubFilter")?.Value ?? "",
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
            });
        }

        return signatures;
    }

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
