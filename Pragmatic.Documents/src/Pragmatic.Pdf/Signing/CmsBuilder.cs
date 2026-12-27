using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Pragmatic.Pdf.Signing;

/// <summary>
///     A CMS detached signature (RFC 5652) built on <c>System.Formats.Asn1</c>: one signer, SHA-256, RSA PKCS#1 v1.5 or ECDSA,
///     the signing certificate and its chain included, the signed attributes content-type and message-digest, plus
///     signing-time (PKCS#7, as Adobe reads it) or signing-certificate-v2 (CAdES, which PAdES-B requires). The framework's
///     PKCS package is not used, so the library ships without it.
/// </summary>
internal static class CmsBuilder
{
    /// <summary>
    ///     The DER of the signature over <paramref name="digest" />, the SHA-256 of the signed bytes. With a
    ///     <paramref name="stamp" />, the signature value is time-stamped and the token goes into the unsigned attributes
    ///     (RFC 3161 appendix A).
    /// </summary>
    public static byte[] Sign(byte[] digest, X509Certificate2 certificate, IReadOnlyList<X509Certificate2> chain, PdfSignatureFormat format, DateTimeOffset signingTime, Func<byte[], byte[]>? stamp)
    {
        // The signed attributes, as a SET OF: what the signature is computed over.
        var attributes = new AsnWriter(AsnEncodingRules.DER);
        using (attributes.PushSetOf())
        {
            WriteAttribute(attributes, CmsOids.ContentType, w => w.WriteObjectIdentifier(CmsOids.Data));
            WriteAttribute(attributes, CmsOids.MessageDigest, w => w.WriteOctetString(digest));
            if (format == PdfSignatureFormat.Pades)
            {
                WriteAttribute(attributes, CmsOids.SigningCertificateV2, w =>
                {
                    using (w.PushSequence())
                    using (w.PushSequence())
                    using (w.PushSequence())
                    {
                        // ESSCertIDv2 with the default algorithm (SHA-256) left out, as RFC 5035 allows.
                        w.WriteOctetString(SHA256.HashData(certificate.RawData));
                    }
                });
            }
            else
            {
                WriteAttribute(attributes, CmsOids.SigningTime, w => w.WriteUtcTime(signingTime.UtcDateTime));
            }
        }

        var signedAttributes = attributes.Encode();
        var (signature, algorithm) = SignBytes(signedAttributes, certificate);
        var token = stamp?.Invoke(signature);

        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier(CmsOids.SignedData);
            using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true)))
            using (writer.PushSequence())
            {
                writer.WriteInteger(1);
                using (writer.PushSetOf())
                    WriteAlgorithm(writer, CmsOids.Sha256, nullParameters: false);
                using (writer.PushSequence())
                    writer.WriteObjectIdentifier(CmsOids.Data);
                using (writer.PushSetOf(new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true)))
                {
                    writer.WriteEncodedValue(certificate.RawData);
                    foreach (var link in chain)
                    {
                        if (!link.RawData.AsSpan().SequenceEqual(certificate.RawData))
                            writer.WriteEncodedValue(link.RawData);
                    }
                }

                using (writer.PushSetOf())
                using (writer.PushSequence())
                {
                    writer.WriteInteger(1);
                    using (writer.PushSequence())
                    {
                        writer.WriteEncodedValue(certificate.IssuerName.RawData);
                        writer.WriteInteger(certificate.SerialNumberBytes.Span);
                    }

                    WriteAlgorithm(writer, CmsOids.Sha256, nullParameters: false);
                    // The same attributes under the implicit [0] tag of SignerInfo.
                    writer.WriteEncodedValue(Retag(signedAttributes, new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true)));
                    WriteAlgorithm(writer, algorithm, nullParameters: algorithm == CmsOids.Sha256WithRsa);
                    writer.WriteOctetString(signature);
                    if (token is not null)
                    {
                        using (writer.PushSetOf(new Asn1Tag(TagClass.ContextSpecific, 1, isConstructed: true)))
                            WriteAttribute(writer, CmsOids.SignatureTimestampToken, w => w.WriteEncodedValue(token));
                    }
                }
            }
        }

        return writer.Encode();
    }

    /// <summary>Whether the certificate carries a private key this builder signs with.</summary>
    public static bool CanSign(X509Certificate2 certificate)
    {
        if (!certificate.HasPrivateKey)
            return false;
        using var rsa = certificate.GetRSAPrivateKey();
        if (rsa is not null)
            return true;
        using var ecdsa = certificate.GetECDsaPrivateKey();
        return ecdsa is not null;
    }

    private static (byte[] Signature, string Algorithm) SignBytes(byte[] data, X509Certificate2 certificate)
    {
        using var rsa = certificate.GetRSAPrivateKey();
        if (rsa is not null)
            return (rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1), CmsOids.Sha256WithRsa);
        using var ecdsa = certificate.GetECDsaPrivateKey()
            ?? throw new ArgumentException("The certificate has no RSA or ECDSA private key.", nameof(certificate));
        return (ecdsa.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence), CmsOids.EcdsaWithSha256);
    }

    private static void WriteAttribute(AsnWriter writer, string oid, Action<AsnWriter> value)
    {
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier(oid);
            using (writer.PushSetOf())
                value(writer);
        }
    }

    private static void WriteAlgorithm(AsnWriter writer, string oid, bool nullParameters)
    {
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier(oid);
            if (nullParameters)
                writer.WriteNull();
        }
    }

    /// <summary>
    ///     The same encoded attributes under another one-byte tag: the SET OF as SignerInfo's [0], or back. Only the tag byte
    ///     changes: re-encoding would sort another producer's attributes, and the signature is over its bytes as they are.
    /// </summary>
    public static byte[] Retag(ReadOnlySpan<byte> encoded, Asn1Tag tag)
    {
        var bytes = encoded.ToArray();
        bytes[0] = tag.TagClass == TagClass.ContextSpecific ? (byte)(0xA0 | tag.TagValue) : (byte)0x31;
        return bytes;
    }
}
