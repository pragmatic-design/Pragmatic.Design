using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Pragmatic.Pdf.Signing;

/// <summary>
///     The shape a certificate, a revocation list and an OCSP response share (RFC 5280 §4.1, §5.1; RFC 6960 §4.2.1): the signed
///     part as it is encoded, the signature algorithm, and the signature over that part.
/// </summary>
internal sealed record SignedStructure(ReadOnlyMemory<byte> Signed, string Algorithm, byte[] Signature)
{
    /// <summary>The three parts of <paramref name="encoded" />, whose signed part is its first element; the rest of the outer sequence is left unread.</summary>
    public static SignedStructure Read(ReadOnlyMemory<byte> encoded) => Read(new AsnReader(encoded, AsnEncodingRules.DER).ReadSequence());

    /// <summary>The three parts read from an outer sequence positioned at its first element.</summary>
    public static SignedStructure Read(AsnReader outer)
    {
        var signed = outer.ReadEncodedValue();
        var algorithm = outer.ReadSequence().ReadObjectIdentifier();
        var signature = outer.ReadBitString(out _);
        return new SignedStructure(signed, algorithm, signature);
    }

    /// <summary>Whether the signature verifies with <paramref name="key" />'s public key under the algorithm named.</summary>
    public bool VerifiesWith(X509Certificate2 key)
    {
        try
        {
            return Verifies(key);
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    private bool Verifies(X509Certificate2 key)
    {
        var data = Signed.Span;
        switch (Algorithm)
        {
            case CmsOids.Sha1WithRsa or CmsOids.Sha256WithRsa or CmsOids.Sha384WithRsa or CmsOids.Sha512WithRsa:
            {
                using var rsa = key.GetRSAPublicKey();
                return rsa is not null && rsa.VerifyData(data, Signature, Hash(Algorithm), RSASignaturePadding.Pkcs1);
            }

            case CmsOids.EcdsaWithSha256 or CmsOids.EcdsaWithSha384 or CmsOids.EcdsaWithSha512:
            {
                using var ecdsa = key.GetECDsaPublicKey();
                return ecdsa is not null && ecdsa.VerifyData(data, Signature, Hash(Algorithm), DSASignatureFormat.Rfc3279DerSequence);
            }

            default:
                return false;
        }
    }

    private static HashAlgorithmName Hash(string algorithm) => algorithm switch
    {
        CmsOids.Sha1WithRsa => HashAlgorithmName.SHA1,
        CmsOids.Sha384WithRsa or CmsOids.EcdsaWithSha384 => HashAlgorithmName.SHA384,
        CmsOids.Sha512WithRsa or CmsOids.EcdsaWithSha512 => HashAlgorithmName.SHA512,
        _ => HashAlgorithmName.SHA256,
    };
}
