using System.Security.Cryptography.X509Certificates;

namespace Pragmatic.Pdf.Signing;

/// <summary>
///     Checks each certificate of a chain but its trust anchor against the lists and responses its issuer signed. A revocation
///     at or before the validation time revokes it, whatever the data's age. Otherwise it is good when data speaks for that time:
///     data issued at or after it, which would list a revocation made before, or data whose period still covers it.
/// </summary>
internal sealed class RevocationChecker(List<RevocationList> lists, List<OcspResponse> responses)
{
    public static RevocationChecker From(PdfTrustOptions options)
        => new([.. options.Crls.Select(RevocationList.Read).OfType<RevocationList>()], [.. options.OcspResponses.Select(OcspResponse.Read).OfType<OcspResponse>()]);

    /// <summary>Data fetched later, read like the data given; bytes that do not decode are dropped.</summary>
    public void Add(byte[] data, bool ocsp)
    {
        if (ocsp && OcspResponse.Read(data) is { } response)
            responses.Add(response);
        else if (!ocsp && RevocationList.Read(data) is { } list)
            lists.Add(list);
    }

    /// <summary>Whether any data speaks for <paramref name="certificate" /> at the time, or revokes it.</summary>
    public bool Speaks(X509Certificate2 certificate, X509Certificate2 issuer, DateTimeOffset time)
        => Examine(certificate, issuer, time) is var (spoken, revokedAt) && (spoken || revokedAt is not null);

    /// <param name="chain">From the signer's certificate to the root.</param>
    /// <param name="time">The validation time.</param>
    public RevocationCheck Check(IReadOnlyList<X509Certificate2> chain, DateTimeOffset time)
    {
        X509Certificate2? unknown = null;
        (X509Certificate2 Certificate, DateTimeOffset At)? later = null;
        for (var i = 0; i + 1 < chain.Count; i++)
        {
            var (certificate, issuer) = (chain[i], chain[i + 1]);
            var (spoken, revokedAt) = Examine(certificate, issuer, time);
            if (revokedAt is { } at && at <= time)
                return new RevocationCheck(PdfRevocationStatus.Revoked, certificate, at, $"{certificate.Subject} was revoked at {Format(at)}, before the validation time {Format(time)}.");
            if (revokedAt is { } after)
                later ??= (certificate, after);
            if (!spoken)
                unknown ??= certificate;
        }

        if (unknown is not null)
            return new RevocationCheck(PdfRevocationStatus.Unknown, later?.Certificate, later?.At, $"No revocation data signed by its issuer speaks for {unknown.Subject} at {Format(time)}.");
        return new RevocationCheck(PdfRevocationStatus.Good, later?.Certificate, later?.At, null);
    }

    /// <summary>Whether data speaks for the certificate at the time, and the earliest revocation any of it states.</summary>
    private (bool Spoken, DateTimeOffset? RevokedAt) Examine(X509Certificate2 certificate, X509Certificate2 issuer, DateTimeOffset time)
    {
        var spoken = false;
        DateTimeOffset? revokedAt = null;
        foreach (var list in lists)
        {
            if (!list.IsFrom(issuer))
                continue;
            revokedAt = Earliest(revokedAt, list.RevokedAt(certificate));
            spoken |= Covers(list.ThisUpdate, list.NextUpdate, time);
        }

        foreach (var response in responses)
        {
            if (response.About(certificate, issuer) is not { } answer)
                continue;
            revokedAt = Earliest(revokedAt, answer.RevokedAt);
            spoken |= Covers(answer.ThisUpdate, answer.NextUpdate, time);
        }

        return (spoken, revokedAt);
    }

    private static bool Covers(DateTimeOffset thisUpdate, DateTimeOffset? nextUpdate, DateTimeOffset time)
        => thisUpdate >= time || (thisUpdate <= time && nextUpdate is { } next && time <= next);

    private static DateTimeOffset? Earliest(DateTimeOffset? a, DateTimeOffset? b) => a is null ? b : b is null ? a : a < b ? a : b;

    private static string Format(DateTimeOffset time) => X509Values.Format(time);
}
