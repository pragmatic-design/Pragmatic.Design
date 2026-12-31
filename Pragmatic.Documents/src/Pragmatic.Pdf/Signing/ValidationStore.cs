using System.Security.Cryptography.X509Certificates;
using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Forms;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Pdf.Signing;

/// <summary>
///     The DSS being written: what it held, what the options give and what was fetched. An object is written into the update
///     the first time a signature needs it, and reused after; what the DSS held keeps its reference, and a list or response
///     given that it already holds is not stored again. An entry the DSS held that does not decode is not carried over.
/// </summary>
internal sealed class ValidationStore
{
    private readonly PdfEditSession _session;
    private readonly DssData _existing;
    private readonly List<Stored<X509Certificate2>> _certificates;
    private readonly List<Stored<RevocationList>> _crls;
    private readonly List<Stored<OcspResponse>> _ocsps;
    private readonly Dictionary<string, PdfDictionary> _vri = new(StringComparer.Ordinal);

    public ValidationStore(PdfEditSession session, DssData existing, PdfValidationDataOptions options)
    {
        _session = session;
        _existing = existing;
        _certificates = [.. existing.Certificates.Select(e => new Stored<X509Certificate2>(e.Data, e.Certificate!) { Reference = e.Reference })];
        _crls = [.. Parsed(existing.Crls, RevocationList.Read)];
        _ocsps = [.. Parsed(existing.Ocsps, OcspResponse.Read)];
        foreach (var crl in options.Crls.Where(c => !_crls.Exists(s => s.Data.AsSpan().SequenceEqual(c))))
            Fetched(crl, ocsp: false);
        foreach (var ocsp in options.OcspResponses.Where(o => !_ocsps.Exists(s => s.Data.AsSpan().SequenceEqual(o))))
            Fetched(ocsp, ocsp: true);
    }

    /// <summary>The certificates the DSS held: issuers a chain may link through.</summary>
    public IEnumerable<X509Certificate2> Certificates => _existing.CertificateObjects;

    /// <summary>The reference <paramref name="certificate" /> is stored under, written now if it was not.</summary>
    public PdfReference Certificate(X509Certificate2 certificate)
    {
        var stored = _certificates.Find(s => s.Data.AsSpan().SequenceEqual(certificate.RawData));
        if (stored is null)
        {
            stored = new Stored<X509Certificate2>(certificate.RawData, certificate);
            _certificates.Add(stored);
        }

        return Written(stored);
    }

    /// <summary>A list or response fetched, or given, kept as a candidate until a certificate needs it. One that does not decode is dropped.</summary>
    public void Fetched(byte[] data, bool ocsp)
    {
        if (ocsp && OcspResponse.Read(data) is { } response)
            _ocsps.Add(new Stored<OcspResponse>(data, response));
        else if (!ocsp && RevocationList.Read(data) is { } list)
            _crls.Add(new Stored<RevocationList>(data, list));
    }

    /// <summary>
    ///     Whether any list or response speaks for <paramref name="certificate" />: each that does is stored and noted in
    ///     <paramref name="entry" />, with the certificates a response carries.
    /// </summary>
    public bool Speaking(X509Certificate2 certificate, X509Certificate2 issuer, VriEntry entry)
    {
        var spoken = false;
        foreach (var crl in _crls.Where(c => c.Value.IsFrom(issuer)))
        {
            entry.Crls.Add(Written(crl));
            spoken = true;
        }

        foreach (var ocsp in _ocsps.Where(o => o.Value.About(certificate, issuer) is not null))
        {
            entry.Ocsps.Add(Written(ocsp));
            foreach (var carried in ocsp.Value.Certificates)
                entry.Certificates.Add(Certificate(carried));
            spoken = true;
        }

        return spoken;
    }

    public void Vri(string key, VriEntry entry) => _vri[key] = entry.ToDictionary();

    /// <summary>The DSS written into the update, everything it held that decodes kept, and the catalog pointed at it.</summary>
    public void WriteTo(PdfEditSession session)
    {
        var vri = new PdfDictionary();
        if (_existing.Vri is { } held)
        {
            foreach (var (key, value) in held.Entries)
                vri.Set(key, value);
        }

        foreach (var (key, value) in _vri)
            vri.Set(PdfNames.Of(key), value);
        var dss = new PdfDictionary()
            .Set("Certs", References(_certificates))
            .Set("CRLs", References(_crls))
            .Set("OCSPs", References(_ocsps))
            .Set("VRI", vri);
        var catalog = FormObjects.Copy(session.Catalog);
        catalog.Set("DSS", session.Update.Add(dss, PdfCompression.None));
        session.ReplaceCatalog(catalog);
    }

    private PdfReference Written<T>(Stored<T> stored) where T : class
        => stored.Reference ??= _session.Update.AddStream(new PdfDictionary(), stored.Data);

    private static PdfArray References<T>(List<Stored<T>> stored) where T : class
    {
        var array = new PdfArray();
        foreach (var item in stored)
        {
            if (item.Reference is { } reference)
                array.Add(reference);
        }

        return array;
    }

    private static IEnumerable<Stored<T>> Parsed<T>(List<DssData.Entry> entries, Func<byte[], T?> parse) where T : class
    {
        foreach (var entry in entries)
        {
            if (parse(entry.Data) is { } value)
                yield return new Stored<T>(entry.Data, value) { Reference = entry.Reference };
        }
    }

    /// <summary>An object of the DSS: its bytes, what they parse to, and its reference once written.</summary>
    private sealed class Stored<T>(byte[] data, T value) where T : class
    {
        public byte[] Data { get; } = data;

        public T Value { get; } = value;

        public PdfReference? Reference { get; set; }
    }
}
