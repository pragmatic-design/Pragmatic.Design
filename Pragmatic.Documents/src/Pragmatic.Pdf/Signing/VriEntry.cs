using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Signing;

/// <summary>What one signature's validation needs from the DSS (its VRI entry): the stored certificates, lists and responses, each once.</summary>
internal sealed class VriEntry
{
    public HashSet<PdfReference> Certificates { get; } = [];

    public HashSet<PdfReference> Crls { get; } = [];

    public HashSet<PdfReference> Ocsps { get; } = [];

    public PdfDictionary ToDictionary()
    {
        var dictionary = new PdfDictionary();
        Add(dictionary, "Cert", Certificates);
        Add(dictionary, "CRL", Crls);
        Add(dictionary, "OCSP", Ocsps);
        return dictionary;
    }

    private static void Add(PdfDictionary dictionary, string key, HashSet<PdfReference> references)
    {
        if (references.Count == 0)
            return;
        var array = new PdfArray(references.Count);
        foreach (var reference in references.OrderBy(r => r.Number))
            array.Add(reference);
        dictionary.Set(key, array);
    }
}
