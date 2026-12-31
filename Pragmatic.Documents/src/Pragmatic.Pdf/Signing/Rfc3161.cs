using System.Formats.Asn1;
using System.Net.Http;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace Pragmatic.Pdf.Signing;

/// <summary>
///     RFC 3161 on <c>System.Formats.Asn1</c>: the request over the SHA-256 of a signature, with a nonce and the authority's
///     certificate asked for; the response checked for its status; the token for its imprint and nonce.
/// </summary>
internal static class Rfc3161
{
    /// <summary>
    ///     Asks <paramref name="authority" /> for a token over <paramref name="signature" />: the DER <c>TimeStampToken</c>, a
    ///     CMS ContentInfo.
    /// </summary>
    /// <exception cref="TimestampFailedException">The authority failed, refused, or answered with a token that does not cover the signature.</exception>
    public static byte[] RequestToken(IPdfTimestampAuthority authority, byte[] signature) => RequestTokenOver(authority, SHA256.HashData(signature));

    /// <summary>
    ///     Asks <paramref name="authority" /> for a token over the SHA-256 <paramref name="imprint" /> given: for a document
    ///     time-stamp, the digest of the bytes its range covers.
    /// </summary>
    /// <exception cref="TimestampFailedException">As for a signature's token.</exception>
    public static byte[] RequestTokenOver(IPdfTimestampAuthority authority, byte[] imprint)
    {
        var nonce = new BigInteger(RandomNumberGenerator.GetBytes(8), isUnsigned: true, isBigEndian: true);
        byte[] response;
        try
        {
            response = authority.RequestTimestamp(BuildRequest(imprint, nonce));
        }
        catch (HttpRequestException e)
        {
            throw new TimestampFailedException("The time-stamping authority could not be reached: " + e.Message, e);
        }

        try
        {
            var token = ReadResponse(response);
            var info = ReadToken(token);
            if (info.HashAlgorithm != HashAlgorithmName.SHA256 || !info.Imprint.AsSpan().SequenceEqual(imprint))
                throw new TimestampFailedException("The time-stamp token does not cover what was stamped: its imprint differs from the one requested.");
            if (info.Nonce is { } echoed && echoed != nonce)
                throw new TimestampFailedException("The time-stamp token echoes another request's nonce.");
            return token;
        }
        catch (Exception e) when (e is AsnContentException or CryptographicException or OverflowException)
        {
            throw new TimestampFailedException("The time-stamping authority's answer cannot be read: " + e.Message, e);
        }
    }

    /// <summary><c>TimeStampReq</c>: version 1, the SHA-256 imprint, a nonce, the authority's certificate asked for.</summary>
    private static byte[] BuildRequest(byte[] sha256Imprint, BigInteger nonce)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteInteger(1);
            using (writer.PushSequence())
            {
                using (writer.PushSequence())
                    writer.WriteObjectIdentifier(CmsOids.Sha256);
                writer.WriteOctetString(sha256Imprint);
            }

            writer.WriteInteger(nonce);
            writer.WriteBoolean(true);
        }

        return writer.Encode();
    }

    /// <summary>The token out of a <c>TimeStampResp</c> whose status is granted (0) or granted with modifications (1).</summary>
    private static byte[] ReadResponse(byte[] response)
    {
        var reader = new AsnReader(response, AsnEncodingRules.BER).ReadSequence();
        var statusInfo = reader.ReadSequence();
        var status = (int)statusInfo.ReadInteger();
        if (status is not (0 or 1))
        {
            var text = new StringBuilder();
            if (statusInfo.HasData && statusInfo.PeekTag() == Asn1Tag.Sequence)
            {
                var strings = statusInfo.ReadSequence();
                while (strings.HasData)
                    text.Append(strings.ReadCharacterString(UniversalTagNumber.UTF8String)).Append(' ');
            }

            throw new TimestampFailedException($"The time-stamping authority refused the request (status {status}): {text.ToString().Trim()}");
        }

        if (!reader.HasData)
            throw new TimestampFailedException("The time-stamping authority granted the request but sent no token.");
        return reader.ReadEncodedValue().ToArray();
    }

    /// <summary>Reads a <c>TimeStampToken</c>: the TSTInfo inside its signed data, with its time, imprint and nonce.</summary>
    /// <exception cref="AsnContentException">The token is not one.</exception>
    public static TimestampToken ReadToken(ReadOnlyMemory<byte> token)
    {
        var contentInfo = new AsnReader(token, AsnEncodingRules.BER).ReadSequence();
        if (contentInfo.ReadObjectIdentifier() != CmsOids.SignedData)
            throw new AsnContentException("The time-stamp token is not a CMS SignedData.");
        var signedData = contentInfo.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0)).ReadSequence();
        signedData.ReadInteger();
        signedData.ReadSetOf();
        var encapsulated = signedData.ReadSequence();
        if (encapsulated.ReadObjectIdentifier() != CmsOids.TstInfo)
            throw new AsnContentException("The time-stamp token's content is not a TSTInfo.");
        var content = encapsulated.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0)).ReadOctetString();

        var info = new AsnReader(content, AsnEncodingRules.BER).ReadSequence();
        info.ReadInteger(); // version
        info.ReadObjectIdentifier(); // policy
        var imprint = info.ReadSequence();
        var algorithm = CmsOids.Digest(imprint.ReadSequence().ReadObjectIdentifier());
        var hash = imprint.ReadOctetString();
        info.ReadInteger(); // serial number
        var time = info.ReadGeneralizedTime();
        BigInteger? nonce = null;
        while (info.HasData)
        {
            if (info.PeekTag() == Asn1Tag.Integer)
                nonce = info.ReadInteger();
            else
                info.ReadEncodedValue(); // accuracy, ordering, the authority's name, extensions
        }

        return new TimestampToken(time, hash, algorithm, nonce, content);
    }
}
