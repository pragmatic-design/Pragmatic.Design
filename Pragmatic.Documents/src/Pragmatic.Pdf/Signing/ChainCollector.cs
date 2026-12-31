using System.Security.Cryptography.X509Certificates;

namespace Pragmatic.Pdf.Signing;

/// <summary>
///     The chain of a certificate as long-term validation data needs it: each certificate's issuer found among those at hand
///     by name and confirmed by its signature, up to one that issued itself. Nothing is judged here, trust included: a
///     validator decides that later, from what is stored.
/// </summary>
internal static class ChainCollector
{
    private const int Longest = 16;

    /// <returns>The chain from <paramref name="leaf" /> to its root; or the chain as far as it goes, and the certificate whose issuer is missing.</returns>
    public static (List<X509Certificate2> Chain, X509Certificate2? Orphan) Collect(X509Certificate2 leaf, IReadOnlyList<X509Certificate2> pool)
    {
        var chain = new List<X509Certificate2> { leaf };
        var current = leaf;
        while (!IsRoot(current))
        {
            if (chain.Count == Longest)
                return (chain, current);
            var issuer = pool.FirstOrDefault(c => !ReferenceEquals(c, current) && X509Values.IssuedBy(current, c) && Verifies(current, c));
            if (issuer is null)
                return (chain, current);
            chain.Add(issuer);
            current = issuer;
        }

        return (chain, null);
    }

    /// <summary>A certificate that issued itself: its own name as issuer, and its own key's signature.</summary>
    public static bool IsRoot(X509Certificate2 certificate) => X509Values.IssuedBy(certificate, certificate) && Verifies(certificate, certificate);

    private static bool Verifies(X509Certificate2 certificate, X509Certificate2 issuer) => SignedStructure.Read(certificate.RawData).VerifiesWith(issuer);
}
