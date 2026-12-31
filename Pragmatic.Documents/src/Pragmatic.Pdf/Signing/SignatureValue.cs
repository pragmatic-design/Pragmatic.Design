using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Pragmatic.Pdf.Signing;

/// <summary>
///     A signature value made outside the process, checked against the certificate's public key before it goes into a file:
///     RSA PKCS#1 v1.5, or ECDSA as a DER sequence or as IEEE P1363 (r ‖ s, what PKCS#11 tokens and most cloud services
///     return), which CMS needs as a DER sequence.
/// </summary>
internal static class SignatureValue
{
    /// <summary>The value as CMS writes it, or null when it does not verify over <paramref name="hash" />.</summary>
    public static byte[]? Check(X509Certificate2 certificate, byte[] hash, byte[] value)
    {
        try
        {
            using var rsa = certificate.GetRSAPublicKey();
            if (rsa is not null)
                return rsa.VerifyHash(hash, value, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1) ? value : null;
            using var ecdsa = certificate.GetECDsaPublicKey();
            if (ecdsa is null)
                return null;
            if (ecdsa.VerifyHash(hash, value, DSASignatureFormat.Rfc3279DerSequence))
                return value;
            return ecdsa.VerifyHash(hash, value, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)
                ? ToDer(ecdsa, hash, value)
                : null;
        }
        catch (CryptographicException)
        {
            // A value of the wrong shape for the key (a length the format cannot have) is a value that does not verify.
            return null;
        }
    }

    /// <summary>r ‖ s as the DER sequence of two integers; checked again in its new form, so a conversion error is not written.</summary>
    private static byte[]? ToDer(ECDsa ecdsa, byte[] hash, byte[] p1363)
    {
        var half = p1363.Length / 2;
        var writer = new System.Formats.Asn1.AsnWriter(System.Formats.Asn1.AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteIntegerUnsigned(Minimal(p1363.AsSpan(0, half)));
            writer.WriteIntegerUnsigned(Minimal(p1363.AsSpan(half)));
        }

        var der = writer.Encode();
        return ecdsa.VerifyHash(hash, der, DSASignatureFormat.Rfc3279DerSequence) ? der : null;
    }

    // The fixed-width half without its leading zero bytes: DER wants an integer's shortest form.
    private static ReadOnlySpan<byte> Minimal(ReadOnlySpan<byte> value)
    {
        var start = 0;
        while (start < value.Length - 1 && value[start] == 0)
            start++;
        return value[start..];
    }
}
