using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Signing;

/// <summary>
///     A document's security store (ISO 32000-2 §12.8.4.3, the DSS): the certificates, revocation lists and OCSP responses
///     its catalog keeps for validation, each with the reference it is stored under, and the VRI dictionary as it stands. A
///     stream that does not decode, or a certificate that does not parse, is left out.
/// </summary>
internal sealed class DssData
{
    private DssData(List<Entry> certificates, List<Entry> crls, List<Entry> ocsps, PdfDictionary? vri)
    {
        Certificates = certificates;
        Crls = crls;
        Ocsps = ocsps;
        Vri = vri;
    }

    public List<Entry> Certificates { get; }

    public List<Entry> Crls { get; }

    public List<Entry> Ocsps { get; }

    public PdfDictionary? Vri { get; }

    public IEnumerable<X509Certificate2> CertificateObjects => Certificates.Select(e => e.Certificate!);

    public static DssData Read(PdfEditSession session)
    {
        var dss = session.Get<PdfDictionary>(session.Catalog, "DSS");
        return new DssData(
            [.. Entries(session, dss, "Certs").Select(Parsed).OfType<Entry>()],
            Entries(session, dss, "CRLs"),
            Entries(session, dss, "OCSPs"),
            session.Get<PdfDictionary>(dss, "VRI"));
    }

    /// <summary>The trust options with what the store holds added to what the caller gave.</summary>
    public PdfTrustOptions AddedTo(PdfTrustOptions options) => options with
    {
        Intermediates = [.. options.Intermediates, .. CertificateObjects],
        Crls = [.. options.Crls, .. Crls.Select(e => e.Data)],
        OcspResponses = [.. options.OcspResponses, .. Ocsps.Select(e => e.Data)],
    };

    private static List<Entry> Entries(PdfEditSession session, PdfDictionary? dss, string key)
    {
        var entries = new List<Entry>();
        if (session.Get<PdfArray>(dss, key) is not { } array)
            return entries;
        for (var i = 0; i < array.Count; i++)
        {
            if (array[i] is not PdfIndirect indirect || session.Resolve(indirect) is not PdfStream stream)
                continue;
            try
            {
                entries.Add(new Entry(indirect.Reference, stream.Decode().ToArray(), null));
            }
            catch (PdfReadException)
            {
                // A stream that does not decode holds nothing a validator could use.
            }
        }

        return entries;
    }

    private static Entry? Parsed(Entry entry)
    {
        try
        {
            return entry with { Certificate = X509CertificateLoader.LoadCertificate(entry.Data) };
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    /// <summary>One stored object: where it is, its bytes, and the certificate they hold for an entry of <c>/Certs</c>.</summary>
    public sealed record Entry(PdfReference Reference, byte[] Data, X509Certificate2? Certificate);
}
