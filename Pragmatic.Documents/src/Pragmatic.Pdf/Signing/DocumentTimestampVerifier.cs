using System.Formats.Asn1;
using System.Security.Cryptography;

namespace Pragmatic.Pdf.Signing;

/// <summary>
///     Checks a document time-stamp: the token's imprint against the digest of the bytes its range covers, under the
///     algorithm it names, and the authority's signature over the token. The result reads as a signature's: the digest
///     matches, the authority's signature verifies, the authority is the signer, and the token's time is the time-stamp's.
/// </summary>
internal static class DocumentTimestampVerifier
{
    public const string SubFilter = "ETSI.RFC3161";

    public static CmsCheck Verify(ReadOnlyMemory<byte> token, Func<HashAlgorithmName, byte[]> digestOf)
    {
        TimestampToken info;
        try
        {
            info = Rfc3161.ReadToken(token);
        }
        catch (Exception e) when (e is AsnContentException or CryptographicException or OverflowException)
        {
            return CmsCheck.Failed("The document time-stamp's token cannot be decoded: " + e.Message);
        }

        if (info.HashAlgorithm is not { } algorithm)
            return CmsCheck.Failed("The document time-stamp's imprint uses an algorithm this library does not compute.");
        var covers = digestOf(algorithm).AsSpan().SequenceEqual(info.Imprint);
        var own = CmsVerifier.Verify(token, a => CmsOids.Hash(a, info.SignedContent), withTimestamp: false);
        var valid = own.DigestMatches && own.SignatureValid;
        var problem = !covers ? "The digest of the covered bytes differs from the token's imprint: the file changed after it was time-stamped."
            : !valid ? "The token's own signature does not verify: " + own.Problem
            : null;
        return new CmsCheck(covers, valid, own.Signer, null, problem)
        {
            Certificates = own.Certificates,
            Timestamp = new PdfSignatureTimestamp
            {
                Time = info.Time, CoversSignature = covers, Authority = valid ? own.Signer : null, Certificates = own.Certificates, Problem = problem,
            },
        };
    }
}
