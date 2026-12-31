using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Pragmatic.Pdf.Signing;

/// <summary>
///     Where a certificate says its revocation data is: the OCSP responders of its authority information access (RFC 5280
///     §4.2.2.1) and the HTTP addresses of its distribution points' full names (§4.2.1.13). An extension that does not decode
///     names nothing.
/// </summary>
internal static class CertificateEndpoints
{
    private const string DistributionPoints = "2.5.29.31";
    private static readonly Asn1Tag Zero = new(TagClass.ContextSpecific, 0, isConstructed: true);
    private static readonly Asn1Tag Uri = new(TagClass.ContextSpecific, 6);

    public static IEnumerable<Uri> Responders(X509Certificate2 certificate)
    {
        var access = certificate.Extensions.OfType<X509AuthorityInformationAccessExtension>().FirstOrDefault();
        if (access is null)
            return [];
        try
        {
            return [.. access.EnumerateOcspUris().Select(Http).OfType<Uri>()];
        }
        catch (CryptographicException)
        {
            return [];
        }
    }

    public static IEnumerable<Uri> Lists(X509Certificate2 certificate)
    {
        if (certificate.Extensions[DistributionPoints] is not { } extension)
            return [];
        var found = new List<Uri>();
        try
        {
            var points = new AsnReader(extension.RawData, AsnEncodingRules.DER).ReadSequence();
            while (points.HasData)
            {
                var point = points.ReadSequence();
                if (!point.HasData || point.PeekTag() != Zero)
                    continue;
                var name = point.ReadSequence(Zero);
                if (!name.HasData || name.PeekTag() != Zero)
                    continue; // a name relative to the list's issuer, which names no address
                var full = name.ReadSequence(Zero);
                while (full.HasData)
                {
                    if (full.PeekTag() == Uri && Http(full.ReadCharacterString(UniversalTagNumber.IA5String, Uri)) is { } address)
                        found.Add(address);
                    else
                        full.ReadEncodedValue();
                }
            }
        }
        catch (AsnContentException)
        {
            return found;
        }

        return found;
    }

    private static Uri? Http(string text)
        => System.Uri.TryCreate(text, UriKind.Absolute, out var address) && address.Scheme is "http" or "https" ? address : null;
}
