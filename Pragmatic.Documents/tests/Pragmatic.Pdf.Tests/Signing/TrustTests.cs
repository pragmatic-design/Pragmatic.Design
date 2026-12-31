using System.Security.Cryptography.X509Certificates;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;
using static Pragmatic.Pdf.Tests.Signing.SignatureFiles;

namespace Pragmatic.Pdf.Tests.Signing;

/// <summary>
///     Whether a signer is trusted: its chain built to the roots the caller gives, its revocation read from lists the test's CA
///     signs with the framework's builder, and the time it is judged at taken from a trusted time-stamp. No network: every
///     certificate and list is in the test.
/// </summary>
public class TrustTests
{
    private static readonly DateTimeOffset Today = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly X509Certificate2 Root = TestPki.Root();
    private static readonly X509Certificate2 Signer = TestPki.Issue("CN=Trusted Signer, O=Pragmatic", Root);

    private static readonly PdfTrustOptions Roots = new() { TrustedRoots = [Root], Now = Today };

    [Fact]
    public void A_signer_chained_to_a_trusted_root_and_on_no_list_is_trusted()
    {
        var signature = Judged(SignedBy(Signer), Roots with { Crls = [FreshCrl(Root)] });

        var trust = Assert.IsType<PdfSignatureTrust>(signature.Trust);
        Assert.True(trust.IsTrusted, trust.Problem);
        Assert.True(trust.ChainTrusted);
        Assert.Equal(PdfRevocationStatus.Good, trust.Revocation);
        Assert.Equal([Signer.Thumbprint, Root.Thumbprint], trust.Chain.Select(c => c.Thumbprint));
        Assert.Equal(Today, trust.ValidationTime);
        Assert.False(trust.TimeFromTimestamp);
        Assert.Null(trust.RevokedAt);
    }

    [Fact]
    public void A_signer_its_ca_lists_as_revoked_is_reported_revoked()
    {
        using var revoked = TestPki.Issue("CN=Revoked Signer", Root);
        var at = Today.AddDays(-10);
        var signature = Judged(SignedBy(revoked), Roots with { Crls = [FreshCrl(Root, (revoked, at))] });

        var trust = signature.Trust!;
        Assert.True(signature.IsValid, signature.Problem);
        Assert.True(trust.ChainTrusted);
        Assert.Equal(PdfRevocationStatus.Revoked, trust.Revocation);
        Assert.False(trust.IsTrusted);
        Assert.Equal(at, trust.RevokedAt);
        Assert.Equal(revoked.Thumbprint, trust.RevokedCertificate!.Thumbprint);
        Assert.Contains("revoked", trust.Problem, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_signer_under_a_root_not_trusted_is_not_trusted_and_its_revocation_not_judged()
    {
        using var otherRoot = TestPki.Root("CN=Unknown Root CA");
        using var stranger = TestPki.Issue("CN=Stranger", otherRoot);
        var signature = Judged(SignedBy(stranger, otherRoot), Roots with { Crls = [FreshCrl(otherRoot)] });

        var trust = signature.Trust!;
        Assert.True(signature.IsValid, signature.Problem);
        Assert.False(trust.ChainTrusted);
        Assert.Equal(PdfRevocationStatus.Unknown, trust.Revocation);
        Assert.False(trust.IsTrusted);
        Assert.NotNull(trust.Problem);
    }

    [Fact]
    public void Without_revocation_data_the_chain_is_trusted_and_the_revocation_unknown()
    {
        var trust = Judged(SignedBy(Signer), Roots).Trust!;

        Assert.True(trust.ChainTrusted);
        Assert.Equal(PdfRevocationStatus.Unknown, trust.Revocation);
        Assert.False(trust.IsTrusted);
        Assert.Contains(Signer.Subject, trust.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void A_list_signed_by_another_key_under_the_same_name_speaks_for_nobody()
    {
        using var impostor = TestPki.Root(Root.Subject);
        using var revoked = TestPki.Issue("CN=Listed By An Impostor", Root);
        var forged = FreshCrl(impostor, (revoked, Today.AddDays(-3)));

        var trust = Judged(SignedBy(revoked), Roots with { Crls = [forged] }).Trust!;

        Assert.Equal(PdfRevocationStatus.Unknown, trust.Revocation);
        Assert.Null(trust.RevokedAt);
    }

    [Fact]
    public void An_entry_removed_from_the_list_is_not_a_revocation()
    {
        using var released = TestPki.Issue("CN=Released From Hold", Root);
        var list = TestPki.CrlRemoving(Root, Today.AddDays(-1), Today.AddDays(6), released, Today.AddDays(-5));

        var trust = Judged(SignedBy(released), Roots with { Crls = [list] }).Trust!;

        Assert.Equal(PdfRevocationStatus.Good, trust.Revocation);
        Assert.Null(trust.RevokedAt);
    }

    [Fact]
    public void A_list_whose_next_update_passed_before_the_validation_time_is_stale()
    {
        var stale = TestPki.Crl(Root, Today.AddDays(-30), Today.AddDays(-23));

        var trust = Judged(SignedBy(Signer), Roots with { Crls = [stale] }).Trust!;

        Assert.Equal(PdfRevocationStatus.Unknown, trust.Revocation);
    }

    [Fact]
    public void An_intermediate_given_in_the_options_completes_the_chain_and_needs_its_own_list()
    {
        using var intermediate = TestPki.Issue("CN=Test Issuing CA", Root, ca: true);
        using var signer = TestPki.Issue("CN=Signer Under Intermediate", intermediate);
        var signed = SignedBy(signer); // the file carries the signer's certificate alone

        var withBoth = Judged(signed, Roots with { Intermediates = [intermediate], Crls = [FreshCrl(intermediate), FreshCrl(Root)] }).Trust!;
        Assert.True(withBoth.IsTrusted, withBoth.Problem);
        Assert.Equal([signer.Thumbprint, intermediate.Thumbprint, Root.Thumbprint], withBoth.Chain.Select(c => c.Thumbprint));

        var withoutRootList = Judged(signed, Roots with { Intermediates = [intermediate], Crls = [FreshCrl(intermediate)] }).Trust!;
        Assert.True(withoutRootList.ChainTrusted);
        Assert.Equal(PdfRevocationStatus.Unknown, withoutRootList.Revocation);
        Assert.Contains(intermediate.Subject, withoutRootList.Problem, StringComparison.Ordinal);

        var withoutIntermediate = Judged(signed, Roots with { Crls = [FreshCrl(intermediate), FreshCrl(Root)] }).Trust!;
        Assert.False(withoutIntermediate.ChainTrusted);
    }

    [Fact]
    public void An_intermediate_the_signature_carries_is_used_and_an_intermediate_revoked_revokes_the_signer()
    {
        using var intermediate = TestPki.Issue("CN=Revoked Issuing CA", Root, ca: true);
        using var signer = TestPki.Issue("CN=Signer Under A Revoked CA", intermediate);
        var at = Today.AddDays(-2);

        var trust = Judged(SignedBy(signer, intermediate), Roots with { Crls = [FreshCrl(intermediate), FreshCrl(Root, (intermediate, at))] }).Trust!;

        Assert.True(trust.ChainTrusted);
        Assert.Equal(PdfRevocationStatus.Revoked, trust.Revocation);
        Assert.Equal(intermediate.Thumbprint, trust.RevokedCertificate!.Thumbprint);
        Assert.Equal(at, trust.RevokedAt);
    }

    [Fact]
    public void A_signer_whose_serial_needs_a_sign_byte_is_found_among_the_certificates_the_signature_carries()
    {
        // 0x92... has its high bit set: DER writes it after a 0x00, and the signer must still be told from the root beside it.
        using var signer = TestPki.Issue("CN=Signer With A High Serial", Root, serial: [0x00, 0x92, 0xF5, 0x82, 0x13, 0x0B, 0x6C, 0xFC, 0xBD]);

        var signed = SignedBy(signer, Root);
        var signature = Judged(signed, Roots with { Crls = [FreshCrl(Root)] });

        // The framework finds the signer by the identifier the writer wrote.
        Assert.Equal(signer.Thumbprint, VerifyWithSignedCms(signed).SignerInfos[0].Certificate!.Thumbprint);
        Assert.True(signature.IsValid, signature.Problem);
        Assert.Equal(signer.Thumbprint, signature.Signer!.Thumbprint);
        Assert.True(signature.Trust!.IsTrusted, signature.Trust.Problem);
    }

    [Fact]
    public void Signatures_read_without_trust_options_carry_no_trust()
    {
        var signature = Assert.Single(Ok(Open(SignedBy(Signer)).ReadSignatures()));

        Assert.Null(signature.Trust);
    }

    internal static byte[] FreshCrl(X509Certificate2 issuer, params (X509Certificate2, DateTimeOffset)[] revoked)
        => TestPki.Crl(issuer, Today.AddDays(-1), Today.AddDays(6), revoked);

    internal static byte[] SignedBy(X509Certificate2 signer, params X509Certificate2[] chain)
    {
        var document = Open(Sheets(1));
        Signed(document.Sign(signer, new PdfSignatureOptions { Chain = chain }));
        return Ok(document.SaveIncremental());
    }

    internal static PdfSignature Judged(byte[] signed, PdfTrustOptions trust) => Assert.Single(Ok(Open(signed).ReadSignatures(trust)));
}
