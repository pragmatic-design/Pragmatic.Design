using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Forms;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Signing;

/// <summary>
///     Long-term validation data (ISO 32000-2 §12.8.4.3, PAdES B-LT): for every signature and document time-stamp, the chain of
///     its signer, and of the authority of the token it carries, each certificate but the root with revocation data from its
///     issuer, stored in the catalog's DSS with a VRI entry keyed by the SHA-1 of the signature's value. What the DSS holds
///     already stays and is not stored twice; what is missing comes from the options, then from the source. A certificate
///     nothing speaks for refuses the whole update.
/// </summary>
internal static class ValidationDataWriter
{
    public static (byte[]? File, PdfSignatureError? Error) Write(PdfDocumentReader reader, PdfValidationDataOptions options)
    {
        var session = new PdfEditSession(reader);
        var store = new ValidationStore(session, DssData.Read(session), options);
        foreach (var node in FormTree.Read(session).Nodes)
        {
            if (node.Field.Type != PdfFieldType.Signature
                || session.Get<PdfDictionary>(session.Lookup(node.Reference) as PdfDictionary, "V") is not { } value
                || session.Get<PdfString>(value, "Contents") is not { } contents)
                continue;
            reader.Budget.CheckTime();
            var entry = new VriEntry();
            foreach (var (leaf, carried) in Signers(session, value, contents.Bytes))
            {
                if (Store(store, entry, leaf, carried, options) is { } why)
                    return (null, new PdfSignatureError { Field = node.Field.Name, Failure = PdfSignatureFailure.ValidationDataMissing, Reason = why });
            }

            store.Vri(Convert.ToHexString(SHA1.HashData(contents.Bytes.Span)), entry);
        }

        store.WriteTo(session);
        using var buffer = new MemoryStream(reader.Data.Length + 16384);
        session.WriteTo(buffer);
        return (buffer.ToArray(), null);
    }

    /// <summary>Who stands behind a signature's value: its signer, and the authority of a token it carries; or the authority of a document time-stamp.</summary>
    private static List<(X509Certificate2 Leaf, IReadOnlyList<X509Certificate2> Carried)> Signers(PdfEditSession session, PdfDictionary value, ReadOnlyMemory<byte> contents)
    {
        var found = new List<(X509Certificate2, IReadOnlyList<X509Certificate2>)>();
        var documentTimestamp = session.Get<PdfName>(value, "SubFilter")?.Value == DocumentTimestampVerifier.SubFilter;
        // The covered bytes do not matter here: only who signed, and what certificates came with it.
        var check = CmsVerifier.Verify(contents, static _ => [], withTimestamp: !documentTimestamp);
        if (check.Signer is { } signer)
            found.Add((signer, check.Certificates));
        if (check.Timestamp is { Authority: { } authority } timestamp)
            found.Add((authority, timestamp.Certificates));
        return found;
    }

    /// <summary>Stores the chain of <paramref name="leaf" /> and its revocation data, noting them in <paramref name="entry" />; or why it cannot.</summary>
    private static string? Store(ValidationStore store, VriEntry entry, X509Certificate2 leaf, IReadOnlyList<X509Certificate2> carried, PdfValidationDataOptions options)
    {
        var (chain, orphan) = ChainCollector.Collect(leaf, [.. carried, .. options.Certificates, .. store.Certificates]);
        if (orphan is not null)
            return $"The issuer of {orphan.Subject}, {orphan.Issuer}, is not among the certificates the signature carries or the options give.";
        foreach (var certificate in chain)
            entry.Certificates.Add(store.Certificate(certificate));
        for (var i = 0; i + 1 < chain.Count; i++)
        {
            var (certificate, issuer) = (chain[i], chain[i + 1]);
            if (store.Speaking(certificate, issuer, entry))
                continue;
            if (options.Source is not { } source)
                return $"No revocation data was given for {certificate.Subject}, and no source to fetch it from.";
            var (data, ocsp, why) = RevocationFetcher.Fetch(source, certificate, issuer);
            if (data is null)
                return $"No revocation data could be fetched for {certificate.Subject}: {why}.";
            store.Fetched(data, ocsp);
            if (!store.Speaking(certificate, issuer, entry))
                return $"The revocation data fetched for {certificate.Subject} does not speak for it.";
        }

        return null;
    }
}
