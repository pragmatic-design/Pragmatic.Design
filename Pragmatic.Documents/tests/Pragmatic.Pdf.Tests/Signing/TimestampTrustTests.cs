using System.Security.Cryptography.X509Certificates;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;
using static Pragmatic.Pdf.Tests.Signing.SignatureFiles;
using static Pragmatic.Pdf.Tests.Signing.TrustTests;

namespace Pragmatic.Pdf.Tests.Signing;

/// <summary>
///     The time a signature is judged at: the time-stamp's, when the token is valid and its authority trusted, which keeps a
///     signature good after its certificate expires or is revoked later; now otherwise.
/// </summary>
public class TimestampTrustTests
{
    private static readonly DateTimeOffset Today = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly X509Certificate2 Root = TestPki.Root();
    private static readonly X509Certificate2 Authority = TestPki.Issue("CN=Test TSA, O=Pragmatic", Root, usages: "1.3.6.1.5.5.7.3.8");

    // Valid from January to November 2026: expired on the day the test judges, valid when the time-stamp says it signed.
    private static readonly X509Certificate2 Signer = TestPki.Issue(
        "CN=Expired Signer", Root, notBefore: new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), notAfter: new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero));

    private static readonly PdfTrustOptions Roots = new() { TrustedRoots = [Root], Now = Today };

    [Fact]
    public void A_trusted_time_stamp_judges_the_signature_when_it_was_made_and_an_expired_signer_stays_trusted()
    {
        var trust = Judged(Stamped(Signer, Authority), Roots with { Crls = [FreshCrl(Root)] }).Trust!;

        Assert.True(trust.TimeFromTimestamp);
        Assert.Equal(Noon, trust.ValidationTime);
        Assert.True(trust.IsTrusted, trust.Problem);
    }

    [Fact]
    public void Without_a_time_stamp_the_expired_signer_is_judged_now_and_not_trusted()
    {
        var trust = Judged(SignedBy(Signer), Roots with { Crls = [FreshCrl(Root)] }).Trust!;

        Assert.False(trust.TimeFromTimestamp);
        Assert.Equal(Today, trust.ValidationTime);
        Assert.False(trust.ChainTrusted);
        Assert.NotNull(trust.Problem);
    }

    [Fact]
    public void A_time_stamp_from_an_authority_not_trusted_does_not_move_the_time()
    {
        using var otherRoot = TestPki.Root("CN=Untrusted TSA Root");
        using var stranger = TestPki.Issue("CN=Untrusted TSA", otherRoot, usages: "1.3.6.1.5.5.7.3.8");

        var trust = Judged(Stamped(Signer, stranger), Roots with { Crls = [FreshCrl(Root)] }).Trust!;

        Assert.False(trust.TimeFromTimestamp);
        Assert.Equal(Today, trust.ValidationTime);
        Assert.False(trust.ChainTrusted);
    }

    [Fact]
    public void A_revocation_after_the_time_stamp_leaves_the_signature_good_and_is_still_reported()
    {
        var after = Noon.AddDays(20);
        var trust = Judged(Stamped(Signer, Authority), Roots with { Crls = [FreshCrl(Root, (Signer, after))] }).Trust!;

        Assert.Equal(PdfRevocationStatus.Good, trust.Revocation);
        Assert.True(trust.IsTrusted, trust.Problem);
        Assert.Equal(after, trust.RevokedAt);
    }

    [Fact]
    public void A_revocation_before_the_time_stamp_revokes_the_signature()
    {
        var before = Noon.AddDays(-5);
        var trust = Judged(Stamped(Signer, Authority), Roots with { Crls = [FreshCrl(Root, (Signer, before))] }).Trust!;

        Assert.Equal(PdfRevocationStatus.Revoked, trust.Revocation);
        Assert.Equal(before, trust.RevokedAt);
    }

    private static byte[] Stamped(X509Certificate2 signer, X509Certificate2 authority)
    {
        var document = Open(Sheets(1));
        Signed(document.Sign(signer, new PdfSignatureOptions { Timestamp = new InProcessAuthority(authority, Noon) }));
        return Ok(document.SaveIncremental());
    }
}
