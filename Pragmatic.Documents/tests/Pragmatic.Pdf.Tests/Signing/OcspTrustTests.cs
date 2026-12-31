using System.Security.Cryptography.X509Certificates;
using static Pragmatic.Pdf.Tests.Signing.TrustTests;

namespace Pragmatic.Pdf.Tests.Signing;

/// <summary>
///     Revocation from OCSP responses BouncyCastle builds as the test CA's responder would: signed by the CA itself or by a
///     responder it certified for OCSP signing, and nobody else.
/// </summary>
public class OcspTrustTests
{
    private static readonly DateTimeOffset Today = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly X509Certificate2 Root = TestPki.Root();
    private static readonly X509Certificate2 Signer = TestPki.Issue("CN=Signer Checked By OCSP", Root);

    private static readonly PdfTrustOptions Roots = new() { TrustedRoots = [Root], Now = Today };

    [Fact]
    public void A_good_response_signed_by_the_issuer_makes_the_signer_trusted()
    {
        var response = TestPki.Ocsp(Signer, Root, Root, Today.AddHours(-1), Today.AddDays(1));

        var trust = Judged(SignedBy(Signer), Roots with { OcspResponses = [response] }).Trust!;

        Assert.True(trust.IsTrusted, trust.Problem);
    }

    [Fact]
    public void A_revoked_response_reports_the_signer_revoked_at_its_time()
    {
        var at = Today.AddDays(-4);
        var response = TestPki.Ocsp(Signer, Root, Root, Today.AddHours(-1), Today.AddDays(1), revokedAt: at);

        var trust = Judged(SignedBy(Signer), Roots with { OcspResponses = [response] }).Trust!;

        Assert.Equal(PdfRevocationStatus.Revoked, trust.Revocation);
        Assert.Equal(at, trust.RevokedAt);
        Assert.Equal(Signer.Thumbprint, trust.RevokedCertificate!.Thumbprint);
    }

    [Fact]
    public void A_responder_the_issuer_certified_for_ocsp_signing_speaks_for_it()
    {
        using var responder = TestPki.Issue("CN=Test OCSP Responder", Root, usages: TestPki.OcspSigning);
        var response = TestPki.Ocsp(Signer, Root, responder, Today.AddHours(-1), Today.AddDays(1));

        var trust = Judged(SignedBy(Signer), Roots with { OcspResponses = [response] }).Trust!;

        Assert.Equal(PdfRevocationStatus.Good, trust.Revocation);
    }

    [Fact]
    public void A_responder_without_the_ocsp_signing_usage_speaks_for_nobody()
    {
        using var pretender = TestPki.Issue("CN=Not A Responder", Root);
        var response = TestPki.Ocsp(Signer, Root, pretender, Today.AddHours(-1), Today.AddDays(1), revokedAt: Today.AddDays(-1));

        var trust = Judged(SignedBy(Signer), Roots with { OcspResponses = [response] }).Trust!;

        Assert.Equal(PdfRevocationStatus.Unknown, trust.Revocation);
        Assert.Null(trust.RevokedAt);
    }

    [Fact]
    public void A_response_signed_by_another_key_under_the_issuers_name_speaks_for_nobody()
    {
        using var impostor = TestPki.Root(Root.Subject);
        var response = TestPki.Ocsp(Signer, Root, impostor, Today.AddHours(-1), Today.AddDays(1), revokedAt: Today.AddDays(-1));

        var trust = Judged(SignedBy(Signer), Roots with { OcspResponses = [response] }).Trust!;

        Assert.Equal(PdfRevocationStatus.Unknown, trust.Revocation);
        Assert.Null(trust.RevokedAt);
    }

    [Fact]
    public void A_responder_certified_by_another_ca_speaks_for_nobody()
    {
        using var otherRoot = TestPki.Root("CN=Other CA");
        using var responder = TestPki.Issue("CN=Foreign OCSP Responder", otherRoot, usages: TestPki.OcspSigning);
        var response = TestPki.Ocsp(Signer, Root, responder, Today.AddHours(-1), Today.AddDays(1));

        var trust = Judged(SignedBy(Signer), Roots with { OcspResponses = [response] }).Trust!;

        Assert.Equal(PdfRevocationStatus.Unknown, trust.Revocation);
    }

    [Fact]
    public void A_response_about_another_certificate_says_nothing_about_this_one()
    {
        using var other = TestPki.Issue("CN=Someone Else", Root);
        var response = TestPki.Ocsp(other, Root, Root, Today.AddHours(-1), Today.AddDays(1), revokedAt: Today.AddDays(-1));

        var trust = Judged(SignedBy(Signer), Roots with { OcspResponses = [response] }).Trust!;

        Assert.Equal(PdfRevocationStatus.Unknown, trust.Revocation);
    }

    [Fact]
    public void A_response_naming_the_serial_under_another_issuer_says_nothing_even_signed_by_the_right_one()
    {
        using var otherRoot = TestPki.Root("CN=Issuer Of The Same Serial");
        var response = TestPki.Ocsp(Signer, otherRoot, Root, Today.AddHours(-1), Today.AddDays(1), revokedAt: Today.AddDays(-1));

        var trust = Judged(SignedBy(Signer), Roots with { OcspResponses = [response] }).Trust!;

        Assert.Equal(PdfRevocationStatus.Unknown, trust.Revocation);
        Assert.Null(trust.RevokedAt);
    }

    [Fact]
    public void A_response_whose_next_update_passed_is_stale()
    {
        var response = TestPki.Ocsp(Signer, Root, Root, Today.AddDays(-9), Today.AddDays(-8));

        var trust = Judged(SignedBy(Signer), Roots with { OcspResponses = [response] }).Trust!;

        Assert.Equal(PdfRevocationStatus.Unknown, trust.Revocation);
    }

    [Fact]
    public void Bytes_that_are_not_a_response_are_ignored_and_do_not_fail_the_reading()
    {
        var trust = Judged(SignedBy(Signer), Roots with { OcspResponses = [[0x30, 0x03, 0x0A, 0x01, 0x00], [1, 2, 3]], Crls = [[0x30, 0x80]] }).Trust!;

        Assert.True(trust.ChainTrusted);
        Assert.Equal(PdfRevocationStatus.Unknown, trust.Revocation);
    }
}
