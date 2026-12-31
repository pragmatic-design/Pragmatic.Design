using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Pragmatic.Pdf.Signing;

/// <summary>
///     An OCSP request (RFC 6960 §4.1.1) for one certificate, named by SHA-1 hashes of its issuer's name and key and its serial
///     number, as RFC 5019 asks of a request every responder answers. Unsigned, and without a nonce, which responders that
///     answer from a cache ignore.
/// </summary>
internal static class OcspRequest
{
    public static byte[] For(X509Certificate2 certificate, X509Certificate2 issuer)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence()) // OCSPRequest
        using (writer.PushSequence()) // TBSRequest
        using (writer.PushSequence()) // requestList
        using (writer.PushSequence()) // Request
        using (writer.PushSequence()) // CertID
        {
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier(CmsOids.Sha1);
                writer.WriteNull();
            }

            writer.WriteOctetString(SHA1.HashData(issuer.SubjectName.RawData));
            writer.WriteOctetString(SHA1.HashData(issuer.PublicKey.EncodedKeyValue.RawData));
            writer.WriteIntegerUnsigned(Unsigned(certificate.SerialNumberBytes.Span));
        }

        return writer.Encode();
    }

    private static ReadOnlySpan<byte> Unsigned(ReadOnlySpan<byte> serial)
    {
        while (serial.Length > 1 && serial[0] == 0)
            serial = serial[1..];
        return serial;
    }
}
