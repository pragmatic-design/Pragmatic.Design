using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;
using static Pragmatic.Pdf.Tests.Signing.SignatureFiles;

namespace Pragmatic.Pdf.Tests.Signing;

/// <summary>
///     Signature time-stamps (RFC 3161, PAdES-T): the request the library sends is decoded by the framework's
///     <c>Rfc3161TimestampRequest</c>; the token an in-process authority issues is embedded as the unsigned attribute, read back
///     by the library and checked by the framework's <c>Rfc3161TimestampToken</c>; an authority that fails is a typed error;
///     the HTTP authority speaks the protocol's media types to a server on the loopback address.
/// </summary>
public class TimestampTests
{
    // Within the authority certificate's validity, which starts a day before the test runs: the framework's reader refuses a
    // token whose time its signer's certificate does not cover. Whole seconds, as the token carries them.
    private static readonly DateTimeOffset HalfPast = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 60);

    [Fact]
    public void A_time_stamped_signature_carries_a_token_over_its_value_that_both_readers_accept()
    {
        using var signer = Rsa("CN=Signer");
        using var tsaCertificate = Rsa("CN=Test TSA", timestamping: true);
        var tsa = new InProcessAuthority(tsaCertificate, HalfPast);
        var document = Open(Sheets(1));
        Signed(document.Sign(signer, new PdfSignatureOptions { Timestamp = tsa, Reason = "Stamped" }));
        var signed = Ok(document.SaveIncremental());

        Assert.Equal(1, tsa.Requests);
        var signature = Assert.Single(Ok(Open(signed).ReadSignatures()));
        Assert.True(signature.IsValid, signature.Problem);
        var stamp = Assert.IsType<PdfSignatureTimestamp>(signature.Timestamp);
        Assert.True(stamp.IsValid, stamp.Problem);
        Assert.Equal(HalfPast, stamp.Time);
        Assert.Equal(tsaCertificate.Thumbprint, stamp.Authority!.Thumbprint);

        // The framework's reader: the unsigned attribute is a token that verifies for this signer info.
        var cms = VerifyWithSignedCms(signed);
        var attribute = cms.SignerInfos[0].UnsignedAttributes.Cast<CryptographicAttributeObject>().Single(a => a.Oid.Value == "1.2.840.113549.1.9.16.2.14");
        Assert.True(Rfc3161TimestampToken.TryDecode(attribute.Values[0].RawData, out var token, out _));
        Assert.True(token!.VerifySignatureForSignerInfo(cms.SignerInfos[0], out var tokenSigner, [tsaCertificate]));
        Assert.Equal(tsaCertificate.Thumbprint, tokenSigner!.Thumbprint);
        Assert.Equal(HalfPast, token.TokenInfo.Timestamp);
    }

    [Theory]
    [InlineData("imprint")]
    [InlineData("refused")]
    [InlineData("unreachable")]
    public void An_authority_that_fails_is_a_typed_error_and_the_document_stays_unsigned(string how)
    {
        using var signer = Rsa("CN=Signer");
        using var tsaCertificate = Rsa("CN=Bad TSA", timestamping: true);
        var tsa = new InProcessAuthority(tsaCertificate, HalfPast) { WrongImprint = how == "imprint", Refuse = how == "refused", Unreachable = how == "unreachable" };
        var original = Sheets(1);
        var document = Open(original);

        var error = Refused(document.Sign(signer, new PdfSignatureOptions { Timestamp = tsa }));

        Assert.Equal((PdfSignatureFailure.TimestampFailed, "Signature1"), (error.Failure, error.Field));
        Assert.Equal("PDF_SIGNATURE_TIMESTAMP_FAILED", error.Code);
        Assert.Equal(original, Ok(document.SaveIncremental()));
    }

    [Fact]
    public void The_http_authority_posts_a_timestamp_query_and_reads_the_reply()
    {
        using var signer = Rsa("CN=Signer");
        using var tsaCertificate = Rsa("CN=Loopback TSA", timestamping: true);
        using var server = new LoopbackAuthorityServer(new InProcessAuthority(tsaCertificate, HalfPast));
        var document = Open(Sheets(1));

        Signed(document.Sign(signer, new PdfSignatureOptions { Timestamp = new HttpTimestampAuthority(server.Url, "user", "pass") }));

        Assert.Equal("application/timestamp-query", server.ContentType);
        Assert.Equal("Basic " + Convert.ToBase64String("user:pass"u8.ToArray()), server.Authorization);
        var stamp = Assert.Single(Ok(Open(Ok(document.SaveIncremental())).ReadSignatures())).Timestamp;
        Assert.True(stamp!.IsValid, stamp.Problem);
    }

    [Fact]
    public void An_http_error_from_the_authority_is_a_typed_error()
    {
        using var signer = Rsa("CN=Signer");
        using var tsaCertificate = Rsa("CN=Loopback TSA", timestamping: true);
        using var server = new LoopbackAuthorityServer(new InProcessAuthority(tsaCertificate, HalfPast), status: 503);
        var document = Open(Sheets(1));

        var error = Refused(document.Sign(signer, new PdfSignatureOptions { Timestamp = new HttpTimestampAuthority(server.Url) }));

        Assert.Equal(PdfSignatureFailure.TimestampFailed, error.Failure);
        Assert.Contains("503", error.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void A_token_larger_than_its_room_is_a_typed_error()
    {
        using var signer = Rsa("CN=Signer");
        using var tsaCertificate = Rsa("CN=Test TSA", timestamping: true);
        var document = Open(Sheets(1));

        var error = Refused(document.Sign(signer, new PdfSignatureOptions { Timestamp = new InProcessAuthority(tsaCertificate, HalfPast), TimestampRoom = 16 }));

        Assert.Equal(PdfSignatureFailure.TimestampFailed, error.Failure);
        Assert.Contains(nameof(PdfSignatureOptions.TimestampRoom), error.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void A_token_over_another_signature_is_reported_when_read()
    {
        // A valid token for the first signature moved onto the second: the token verifies, but not for this signature.
        using var signer = Rsa("CN=Signer");
        using var tsaCertificate = Rsa("CN=Test TSA", timestamping: true);
        var document = Open(Sheets(1));
        Signed(document.Sign(signer, new PdfSignatureOptions { Timestamp = new InProcessAuthority(tsaCertificate, HalfPast) }));
        var signed = Ok(document.SaveIncremental());
        var cms = VerifyWithSignedCms(signed);
        var attribute = cms.SignerInfos[0].UnsignedAttributes.Cast<CryptographicAttributeObject>().Single();

        var other = new SignedCms(new ContentInfo(Covered(signed)), detached: true);
        other.ComputeSignature(new CmsSigner(signer) { DigestAlgorithm = new Oid("2.16.840.1.101.3.4.2.1") });
        other.SignerInfos[0].AddUnsignedAttribute(new AsnEncodedData(attribute.Oid, attribute.Values[0].RawData));
        var hex = System.Text.Encoding.ASCII.GetBytes(Convert.ToHexString(other.Encode()));
        var range = ByteRange(signed);
        var swapped = (byte[])signed.Clone();
        swapped.AsSpan((int)range[1] + 1, (int)(range[2] - range[1] - 2)).Fill((byte)'0');
        hex.CopyTo(swapped, range[1] + 1);

        var signature = Assert.Single(Ok(Open(swapped).ReadSignatures()));
        Assert.True(signature.IsValid, signature.Problem);
        Assert.False(signature.Timestamp!.CoversSignature);
        Assert.False(signature.Timestamp.IsValid);
    }
}
