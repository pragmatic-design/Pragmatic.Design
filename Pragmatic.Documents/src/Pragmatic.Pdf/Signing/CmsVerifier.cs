using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Pragmatic.Pdf.Signing;

/// <summary>
///     Checks a CMS detached signature (RFC 5652) against the bytes it covers: the message digest among its signed attributes
///     against the digest of those bytes, under the algorithm the signer names; the signature over the attributes with the
///     signer's public key (RSA PKCS#1 v1.5 or ECDSA); and a time-stamp token among the unsigned attributes. Anything that
///     does not decode is a problem reported, never an exception.
/// </summary>
internal static class CmsVerifier
{
    private static readonly Asn1Tag Zero = new(TagClass.ContextSpecific, 0, isConstructed: true);
    private static readonly Asn1Tag One = new(TagClass.ContextSpecific, 1, isConstructed: true);

    /// <param name="cms">The signature's DER (or BER), padded or not.</param>
    /// <param name="digestOf">The digest of the covered bytes under an algorithm.</param>
    /// <param name="withTimestamp">
    ///     Whether a time-stamp token among the unsigned attributes is checked too. False for the token's own signature: a
    ///     hostile file could nest tokens inside tokens as deep as its size allows.
    /// </param>
    public static CmsCheck Verify(ReadOnlyMemory<byte> cms, Func<HashAlgorithmName, byte[]> digestOf, bool withTimestamp = true)
    {
        try
        {
            return Read(cms, digestOf, withTimestamp);
        }
        catch (Exception e) when (e is AsnContentException or CryptographicException or OverflowException or ArgumentException)
        {
            return CmsCheck.Failed("The signature cannot be decoded: " + e.Message);
        }
    }

    private static CmsCheck Read(ReadOnlyMemory<byte> cms, Func<HashAlgorithmName, byte[]> digestOf, bool withTimestamp)
    {
        var contentInfo = new AsnReader(cms, AsnEncodingRules.BER).ReadSequence();
        if (contentInfo.ReadObjectIdentifier() != CmsOids.SignedData)
            return CmsCheck.Failed("The signature is not a CMS SignedData.");
        var signedData = contentInfo.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0)).ReadSequence();
        signedData.ReadInteger(); // version
        signedData.ReadSetOf(); // digest algorithms
        signedData.ReadSequence(); // encapsulated content info

        var certificates = new List<X509Certificate2>();
        if (signedData.HasData && signedData.PeekTag() == Zero)
        {
            var set = signedData.ReadSetOf(Zero);
            while (set.HasData)
            {
                var encoded = set.ReadEncodedValue();
                if (new AsnReader(encoded, AsnEncodingRules.BER).PeekTag() == Asn1Tag.Sequence)
                    certificates.Add(X509CertificateLoader.LoadCertificate(encoded.Span));
            }
        }

        if (signedData.HasData && signedData.PeekTag() == One)
            signedData.ReadSetOf(One); // revocation data, not read

        var signerInfo = signedData.ReadSetOf().ReadSequence();
        signerInfo.ReadInteger();
        if (signerInfo.PeekTag() != Asn1Tag.Sequence)
            return CmsCheck.Failed("The signer is named by a key identifier, which this library does not resolve.");
        var sid = signerInfo.ReadSequence();
        var issuer = sid.ReadEncodedValue();
        var serial = sid.ReadIntegerBytes();
        var digestAlgorithm = signerInfo.ReadSequence().ReadObjectIdentifier();
        // Without signed attributes (RFC 5652 §5.4) the signature is over the content's digest itself.
        var signedAttributes = signerInfo.HasData && signerInfo.PeekTag() == Zero ? CmsBuilder.Retag(signerInfo.ReadEncodedValue().Span, Asn1Tag.SetOf) : null;
        var signatureAlgorithm = signerInfo.ReadSequence().ReadObjectIdentifier();
        var signature = signerInfo.ReadOctetString();
        byte[]? timestampToken = null;
        if (withTimestamp && signerInfo.HasData && signerInfo.PeekTag() == One)
            timestampToken = TimestampTokenOf(signerInfo.ReadSetOf(One));

        // Serial numbers compared as numbers: the certificate keeps the sign byte DER writes before a high first byte.
        var serialNumber = X509Values.Serial(serial.Span);
        var signer = certificates.Find(c => c.IssuerName.RawData.AsSpan().SequenceEqual(issuer.Span) && X509Values.Serial(c) == serialNumber)
            ?? (certificates.Count > 0 ? certificates[0] : null);
        if (signer is null)
            return CmsCheck.Failed("The signature carries no certificate.");
        if (CmsOids.Digest(digestAlgorithm) is not { } digest)
            return new CmsCheck(false, false, signer, null, $"The signature's digest algorithm ({digestAlgorithm}) is not one this library computes.");

        bool digestMatches;
        bool signatureValid;
        DateTimeOffset? signingTime = null;
        if (signedAttributes is null)
        {
            // The digest is inside the signature: one check answers both questions.
            signatureValid = digestMatches = SignatureVerifies(signer, signatureAlgorithm, digest, digestOf(digest), signature, overHash: true);
        }
        else
        {
            byte[]? messageDigest = null;
            var attributes = new AsnReader(signedAttributes, AsnEncodingRules.BER).ReadSetOf();
            while (attributes.HasData)
            {
                var attribute = attributes.ReadSequence();
                var oid = attribute.ReadObjectIdentifier();
                var values = attribute.ReadSetOf();
                if (oid == CmsOids.MessageDigest)
                    messageDigest = values.ReadOctetString();
                else if (oid == CmsOids.SigningTime)
                    signingTime = values.PeekTag() == Asn1Tag.UtcTime ? values.ReadUtcTime() : values.ReadGeneralizedTime();
            }

            digestMatches = messageDigest is not null && messageDigest.AsSpan().SequenceEqual(digestOf(digest));
            signatureValid = SignatureVerifies(signer, signatureAlgorithm, digest, signedAttributes, signature, overHash: false);
        }

        var problem = !digestMatches ? "The digest of the covered bytes differs from the one signed: the file changed after it was signed."
            : !signatureValid ? "The signature does not verify with the signer's public key."
            : null;
        var check = new CmsCheck(digestMatches, signatureValid, signer, signingTime, problem) { Certificates = certificates };
        return timestampToken is null ? check : check with { Timestamp = TimestampCheck(timestampToken, signature) };
    }

    private static byte[]? TimestampTokenOf(AsnReader unsigned)
    {
        while (unsigned.HasData)
        {
            var attribute = unsigned.ReadSequence();
            var oid = attribute.ReadObjectIdentifier();
            var values = attribute.ReadSetOf();
            if (oid == CmsOids.SignatureTimestampToken)
                return values.ReadEncodedValue().ToArray();
        }

        return null;
    }

    /// <summary>Whether <paramref name="signature" /> verifies with the signer's public key.</summary>
    /// <param name="signer">The signer's certificate.</param>
    /// <param name="algorithm">The signature algorithm the signer names.</param>
    /// <param name="digest">The digest the signer names.</param>
    /// <param name="data">The signed attributes; or, <paramref name="overHash" /> true, the content's digest itself.</param>
    /// <param name="signature">The signature value.</param>
    /// <param name="overHash">Whether <paramref name="data" /> is a digest rather than the bytes to digest.</param>
    private static bool SignatureVerifies(X509Certificate2 signer, string algorithm, HashAlgorithmName digest, byte[] data, byte[] signature, bool overHash)
    {
        switch (algorithm)
        {
            case CmsOids.RsaEncryption or CmsOids.Sha1WithRsa or CmsOids.Sha256WithRsa or CmsOids.Sha384WithRsa or CmsOids.Sha512WithRsa:
            {
                using var rsa = signer.GetRSAPublicKey();
                return rsa is not null && (overHash
                    ? rsa.VerifyHash(data, signature, digest, RSASignaturePadding.Pkcs1)
                    : rsa.VerifyData(data, signature, digest, RSASignaturePadding.Pkcs1));
            }

            case CmsOids.EcdsaWithSha256 or CmsOids.EcdsaWithSha384 or CmsOids.EcdsaWithSha512:
            {
                using var ecdsa = signer.GetECDsaPublicKey();
                return ecdsa is not null && (overHash
                    ? ecdsa.VerifyHash(data, signature, DSASignatureFormat.Rfc3279DerSequence)
                    : ecdsa.VerifyData(data, signature, digest, DSASignatureFormat.Rfc3279DerSequence));
            }

            default:
                return false;
        }
    }

    /// <summary>
    ///     The time-stamp token against the signature it should cover: its imprint recomputed over the signature value, and
    ///     its own signature checked with the certificate it carries.
    /// </summary>
    private static PdfSignatureTimestamp TimestampCheck(byte[] token, byte[] signature)
    {
        try
        {
            var info = Rfc3161.ReadToken(token);
            if (info.HashAlgorithm is not { } algorithm)
                return new PdfSignatureTimestamp { Time = info.Time, Problem = "The token's imprint uses an algorithm this library does not compute." };
            if (!CmsOids.Hash(algorithm, signature).AsSpan().SequenceEqual(info.Imprint))
                return new PdfSignatureTimestamp { Time = info.Time, Problem = "The token's imprint is not the hash of this signature." };
            var own = Verify(token, a => CmsOids.Hash(a, info.SignedContent), withTimestamp: false);
            return new PdfSignatureTimestamp
            {
                Time = info.Time, CoversSignature = true, Authority = own.SignatureValid ? own.Signer : null, Certificates = own.Certificates,
                Problem = own.DigestMatches && own.SignatureValid ? null : "The token's own signature does not verify: " + own.Problem,
            };
        }
        catch (Exception e) when (e is AsnContentException or CryptographicException or OverflowException)
        {
            return new PdfSignatureTimestamp { Problem = "The time-stamp token cannot be decoded: " + e.Message };
        }
    }
}
