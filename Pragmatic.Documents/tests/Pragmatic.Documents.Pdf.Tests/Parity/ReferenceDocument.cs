using System.Security.Cryptography;
using System.Text;
using Pragmatic.Documents.Model;

namespace Pragmatic.Documents.Pdf.Tests.Parity;

/// <summary>One document of the reference set, and the images it names when it names any.</summary>
internal sealed record ReferenceDocument(string Name, DocumentModel Model, bool Images = false)
{
    public string FileName => Name + ".pdf";

    public PdfResources? Resources => Images ? ReferenceImages.Resources : null;

    /// <summary>
    ///     What was rendered, as a digest of the model's JSON and the image bytes: a reference recorded from
    ///     another model is no reference for this one, and the test says so instead of comparing.
    /// </summary>
    public string Digest()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes(DocumentSerializer.Serialize(Model)));
        if (Resources is { } resources)
        {
            foreach (var (name, bytes) in resources.OrderBy(r => r.Key, StringComparer.Ordinal))
            {
                hash.AppendData(Encoding.UTF8.GetBytes(name));
                hash.AppendData(bytes);
            }
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }
}
