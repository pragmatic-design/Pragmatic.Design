using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Pragmatic.Pdf.Signing;

/// <summary>
///     A successful basic OCSP response (RFC 6960 §4.2.1). It speaks for a certificate when one of its single responses names
///     it by issuer and serial number, and it is signed by the issuer itself or by a responder the issuer certified for OCSP
///     signing (§4.2.2.2). A response whose status is <c>unknown</c> says nothing.
/// </summary>
internal sealed class OcspResponse
{
    private const string Basic = "1.3.6.1.5.5.7.48.1.1";
    private const string OcspSigning = "1.3.6.1.5.5.7.3.9";
    private static readonly Asn1Tag Zero = new(TagClass.ContextSpecific, 0, isConstructed: true);
    private static readonly Asn1Tag ByName = new(TagClass.ContextSpecific, 1, isConstructed: true);
    private static readonly Asn1Tag ByKey = new(TagClass.ContextSpecific, 2, isConstructed: true);
    private static readonly Asn1Tag Good = new(TagClass.ContextSpecific, 0);
    private static readonly Asn1Tag Revoked = new(TagClass.ContextSpecific, 1, isConstructed: true);

    private readonly List<X509Certificate2> _certificates;
    private readonly ReadOnlyMemory<byte>? _responderName;
    private readonly byte[]? _responderKeyHash;
    private readonly DateTimeOffset _producedAt;
    private readonly List<(string HashAlgorithm, byte[] NameHash, byte[] KeyHash, string Serial, OcspAnswer Answer)> _answers;
    private readonly SignedStructure _signed;

    private OcspResponse(SignedStructure signed, ReadOnlyMemory<byte>? responderName, byte[]? responderKeyHash, DateTimeOffset producedAt,
        List<(string, byte[], byte[], string, OcspAnswer)> answers, List<X509Certificate2> certificates)
    {
        _signed = signed;
        _responderName = responderName;
        _responderKeyHash = responderKeyHash;
        _producedAt = producedAt;
        _answers = answers;
        _certificates = certificates;
    }

    /// <summary>The certificates the response carries: a delegated responder's, and what links it to its issuer.</summary>
    public IReadOnlyList<X509Certificate2> Certificates => _certificates;

    /// <summary>The response in <paramref name="der" />; null when the bytes are not a successful basic response.</summary>
    public static OcspResponse? Read(byte[] der)
    {
        try
        {
            var response = new AsnReader(der, AsnEncodingRules.DER).ReadSequence();
            if (response.ReadEnumeratedBytes().Span is not [0] || !response.HasData)
                return null;
            var bytes = response.ReadSequence(Zero).ReadSequence();
            if (bytes.ReadObjectIdentifier() != Basic)
                return null;
            var basic = new AsnReader(bytes.ReadOctetString(), AsnEncodingRules.DER).ReadSequence();
            var signed = SignedStructure.Read(basic);
            var certificates = new List<X509Certificate2>();
            if (basic.HasData && basic.PeekTag() == Zero)
            {
                var list = basic.ReadSequence(Zero).ReadSequence();
                while (list.HasData)
                    certificates.Add(X509CertificateLoader.LoadCertificate(list.ReadEncodedValue().Span));
            }

            return ReadData(signed, certificates);
        }
        catch (Exception e) when (e is AsnContentException or CryptographicException or OverflowException)
        {
            return null;
        }
    }

    private static OcspResponse ReadData(SignedStructure signed, List<X509Certificate2> certificates)
    {
        var data = new AsnReader(signed.Signed, AsnEncodingRules.DER).ReadSequence();
        if (data.PeekTag() == Zero)
            data.ReadSequence(Zero); // version
        ReadOnlyMemory<byte>? name = null;
        byte[]? keyHash = null;
        if (data.PeekTag() == ByName)
            name = data.ReadSequence(ByName).ReadEncodedValue();
        else
            keyHash = data.ReadSequence(ByKey).ReadOctetString();
        var producedAt = data.ReadGeneralizedTime();
        var answers = new List<(string, byte[], byte[], string, OcspAnswer)>();
        var responses = data.ReadSequence();
        while (responses.HasData)
        {
            var single = responses.ReadSequence();
            var id = single.ReadSequence();
            var algorithm = id.ReadSequence().ReadObjectIdentifier();
            var nameHash = id.ReadOctetString();
            var issuerKeyHash = id.ReadOctetString();
            var serial = X509Values.Serial(id.ReadIntegerBytes().Span);
            var status = single.PeekTag();
            DateTimeOffset? revokedAt = null;
            if (status == Revoked)
                revokedAt = single.ReadSequence(Revoked).ReadGeneralizedTime();
            else
                single.ReadEncodedValue(); // good, or unknown
            var thisUpdate = single.ReadGeneralizedTime();
            DateTimeOffset? nextUpdate = single.HasData && single.PeekTag() == Zero ? single.ReadSequence(Zero).ReadGeneralizedTime() : null;
            if (status == Good || status == Revoked)
                answers.Add((algorithm, nameHash, issuerKeyHash, serial, new OcspAnswer(thisUpdate, nextUpdate, revokedAt)));
        }

        return new OcspResponse(signed, name, keyHash, producedAt, answers, certificates);
    }

    /// <summary>What the response says about <paramref name="certificate" />, issued by <paramref name="issuer" />; null when it says nothing a validator may believe.</summary>
    public OcspAnswer? About(X509Certificate2 certificate, X509Certificate2 issuer)
    {
        var serial = X509Values.Serial(certificate);
        foreach (var (algorithm, nameHash, keyHash, answerSerial, answer) in _answers)
        {
            if (answerSerial != serial || CmsOids.Digest(algorithm) is not { } digest)
                continue;
            if (!CmsOids.Hash(digest, issuer.SubjectName.RawData).AsSpan().SequenceEqual(nameHash)
                || !CmsOids.Hash(digest, issuer.PublicKey.EncodedKeyValue.RawData).AsSpan().SequenceEqual(keyHash))
                continue;
            return SignedFor(issuer) ? answer : null;
        }

        return null;
    }

    /// <summary>Whether the responder that signed the response may speak for <paramref name="issuer" />'s certificates.</summary>
    private bool SignedFor(X509Certificate2 issuer)
    {
        if (Names(issuer))
            return _signed.VerifiesWith(issuer);
        foreach (var responder in _certificates)
        {
            if (Names(responder) && _signed.VerifiesWith(responder) && Delegated(responder, issuer))
                return true;
        }

        return false;
    }

    private bool Names(X509Certificate2 candidate)
        => _responderName is { } name
            ? name.Span.SequenceEqual(candidate.SubjectName.RawData)
            : _responderKeyHash.AsSpan().SequenceEqual(SHA1.HashData(candidate.PublicKey.EncodedKeyValue.RawData));

    /// <summary>A responder <paramref name="issuer" /> issued, certified for OCSP signing, and valid when the response was produced.</summary>
    private bool Delegated(X509Certificate2 responder, X509Certificate2 issuer)
    {
        if (!X509Values.IssuedBy(responder, issuer) || !SignedStructure.Read(responder.RawData).VerifiesWith(issuer))
            return false;
        if (_producedAt < responder.NotBefore || _producedAt > responder.NotAfter)
            return false;
        return responder.Extensions.OfType<X509EnhancedKeyUsageExtension>()
            .Any(e => e.EnhancedKeyUsages.Cast<Oid>().Any(o => o.Value == OcspSigning));
    }
}
