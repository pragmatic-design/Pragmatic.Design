using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Pragmatic.Pdf.Signing;

/// <summary>
///     Judges a signer: the time first, the time-stamp's when its authority chains to a trusted root at that time, now
///     otherwise; then the signer's chain at that time, built from the certificates the signature carries and the options'
///     intermediates to the options' roots (the machine's when none), with no certificate fetched; then, for a trusted chain,
///     the revocation data, fetched from the source the options name for a certificate nothing given speaks for.
/// </summary>
internal sealed class TrustVerifier(PdfTrustOptions options)
{
    private const string Timestamping = "1.3.6.1.5.5.7.3.8";
    private readonly RevocationChecker _revocation = RevocationChecker.From(options);

    public PdfSignatureTrust Judge(X509Certificate2 signer, IReadOnlyList<X509Certificate2> carried, PdfSignatureTimestamp? timestamp)
    {
        var (time, fromTimestamp) = TimeOf(timestamp);
        var (trusted, chain, problem) = Build(signer, carried, time, usage: null);
        if (!trusted)
            return new PdfSignatureTrust { ValidationTime = time, TimeFromTimestamp = fromTimestamp, Chain = chain, Problem = problem };
        if (options.RevocationSource is { } source)
            FetchMissing(source, chain, time);
        var revocation = _revocation.Check(chain, time);
        return new PdfSignatureTrust
        {
            ValidationTime = time, TimeFromTimestamp = fromTimestamp, ChainTrusted = true, Chain = chain,
            Revocation = revocation.Status, RevokedAt = revocation.RevokedAt, RevokedCertificate = revocation.RevokedCertificate, Problem = revocation.Problem,
        };
    }

    /// <summary>
    ///     Fetches revocation data for each certificate but the root nothing speaks for yet; what is fetched serves the later
    ///     signatures of the file too. A certificate whose endpoints all fail stays unknown.
    /// </summary>
    private void FetchMissing(IPdfRevocationSource source, IReadOnlyList<X509Certificate2> chain, DateTimeOffset time)
    {
        for (var i = 0; i + 1 < chain.Count; i++)
        {
            if (_revocation.Speaks(chain[i], chain[i + 1], time))
                continue;
            var (data, ocsp, _) = RevocationFetcher.Fetch(source, chain[i], chain[i + 1]);
            if (data is not null)
                _revocation.Add(data, ocsp);
        }
    }

    private (DateTimeOffset Time, bool FromTimestamp) TimeOf(PdfSignatureTimestamp? timestamp)
    {
        if (timestamp is { IsValid: true, Authority: { } authority, Time: { } time } && Build(authority, timestamp.Certificates, time, Timestamping).Trusted)
            return (time, true);
        return (options.Now ?? DateTimeOffset.UtcNow, false);
    }

    /// <summary>The chain from <paramref name="leaf" /> at <paramref name="time" />, whether it reaches a trusted root, and why not.</summary>
    private (bool Trusted, IReadOnlyList<X509Certificate2> Chain, string? Problem) Build(X509Certificate2 leaf, IReadOnlyList<X509Certificate2> carried, DateTimeOffset time, string? usage)
    {
        using var chain = new X509Chain();
        var policy = chain.ChainPolicy;
        policy.RevocationMode = X509RevocationMode.NoCheck;
        policy.DisableCertificateDownloads = true;
        policy.VerificationTimeIgnored = false;
        policy.VerificationTime = time.LocalDateTime;
        policy.ExtraStore.AddRange((X509Certificate2[])[.. carried, .. options.Intermediates]);
        if (options.TrustedRoots.Count > 0)
        {
            policy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            policy.CustomTrustStore.AddRange((X509Certificate2[])[.. options.TrustedRoots]);
        }

        if (usage is not null)
            policy.ApplicationPolicy.Add(new Oid(usage));
        var trusted = chain.Build(leaf);
        // The chain's own certificates are released with it.
        IReadOnlyList<X509Certificate2> certificates = [.. chain.ChainElements.Select(e => X509CertificateLoader.LoadCertificate(e.Certificate.RawData))];
        var problem = trusted ? null : string.Join(" ", chain.ChainStatus.Select(s => s.StatusInformation.Trim()).Where(s => s.Length > 0).Distinct());
        return (trusted, certificates, trusted ? null : $"The chain of {leaf.Subject} is not trusted at {X509Values.Format(time)}: {problem}");
    }
}
