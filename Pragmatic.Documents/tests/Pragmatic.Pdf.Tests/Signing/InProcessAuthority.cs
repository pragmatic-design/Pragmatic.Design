using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;

namespace Pragmatic.Pdf.Tests.Signing;

/// <summary>
///     A time-stamping authority in the test: decodes the request with the framework's <see cref="Rfc3161TimestampRequest" />
///     and answers with a TSTInfo signed through <see cref="SignedCms" />. Switches make it misbehave on purpose.
/// </summary>
internal sealed class InProcessAuthority(X509Certificate2 certificate, DateTimeOffset time) : IPdfTimestampAuthority
{
    public int Requests { get; private set; }

    public bool WrongImprint { get; init; }

    public bool Refuse { get; init; }

    public bool Unreachable { get; init; }

    /// <summary>Bytes of an unsigned attribute of the test's own added to every token, to make it as large as a test needs.</summary>
    public int Padding { get; init; }

    public byte[] RequestTimestamp(byte[] request)
    {
        Requests++;
        if (Unreachable)
            throw new HttpRequestException("No route to the authority.");
        Assert.True(Rfc3161TimestampRequest.TryDecode(request, out var decoded, out var consumed), "the request is not a TimeStampReq");
        Assert.Equal(request.Length, consumed);
        Assert.Equal("2.16.840.1.101.3.4.2.1", decoded!.HashAlgorithmId.Value);
        Assert.Equal(32, decoded.GetMessageHash().Length);
        Assert.True(decoded.RequestSignerCertificate);
        Assert.True(decoded.GetNonce().HasValue);

        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            using (writer.PushSequence())
                writer.WriteInteger(Refuse ? 2 : 0); // rejection, or granted
            if (!Refuse)
                writer.WriteEncodedValue(Token(decoded));
        }

        return writer.Encode();
    }

    private byte[] Token(Rfc3161TimestampRequest request)
    {
        var imprint = request.GetMessageHash().ToArray();
        if (WrongImprint)
            imprint[0] ^= 1;
        var info = new AsnWriter(AsnEncodingRules.DER);
        using (info.PushSequence())
        {
            info.WriteInteger(1);
            info.WriteObjectIdentifier("1.2.3.4.5"); // a policy of the test's own
            using (info.PushSequence())
            {
                using (info.PushSequence())
                    info.WriteObjectIdentifier(request.HashAlgorithmId.Value!);
                info.WriteOctetString(imprint);
            }

            info.WriteInteger(Requests);
            info.WriteGeneralizedTime(time, omitFractionalSeconds: true);
            info.WriteInteger(request.GetNonce()!.Value.Span);
        }

        // RFC 3161 §2.4.2: the authority's signature carries a signing-certificate attribute; ESSCertIDv2, SHA-256 by default.
        var signingCertificate = new AsnWriter(AsnEncodingRules.DER);
        using (signingCertificate.PushSequence())
        using (signingCertificate.PushSequence())
        using (signingCertificate.PushSequence())
            signingCertificate.WriteOctetString(SHA256.HashData(certificate.RawData));

        var cms = new SignedCms(new ContentInfo(new Oid("1.2.840.113549.1.9.16.1.4"), info.Encode()), detached: false);
        var signer = new CmsSigner(SubjectIdentifierType.IssuerAndSerialNumber, certificate)
        {
            IncludeOption = X509IncludeOption.EndCertOnly, DigestAlgorithm = new Oid("2.16.840.1.101.3.4.2.1"),
        };
        signer.SignedAttributes.Add(new AsnEncodedData(new Oid("1.2.840.113549.1.9.16.2.47"), signingCertificate.Encode()));
        if (Padding > 0)
        {
            var padding = new AsnWriter(AsnEncodingRules.DER);
            padding.WriteOctetString(new byte[Padding]);
            signer.UnsignedAttributes.Add(new AsnEncodedData(new Oid("1.2.3.4.6"), padding.Encode()));
        }

        cms.ComputeSignature(signer);
        return cms.Encode();
    }
}
