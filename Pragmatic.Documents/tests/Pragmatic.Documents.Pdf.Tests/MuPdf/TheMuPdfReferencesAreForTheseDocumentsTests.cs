using System.Text.Json;
using Pragmatic.Documents.Pdf.Tests.Parity;
using Pragmatic.Testing.Assertions;
using Pragmatic.Testing.Visual;

namespace Pragmatic.Documents.Pdf.Tests.MuPdf;

/// <summary>
///     Every file under <c>References/MuPdf</c> is accounted for with its provenance, and every document of the reference
///     set has its PDF there, rendered from the document as it is today, and a drawing of each of its pages.
/// </summary>
public sealed class TheMuPdfReferencesAreForTheseDocumentsTests
{
    [Fact]
    public void Every_reference_is_listed_and_was_rendered_from_the_document_of_today()
    {
        ReferenceManifest.AssertComplete(MuPdfReferences.Directory);
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(MuPdfReferences.Directory, ReferenceManifest.FileName)));
        var references = manifest.RootElement.GetProperty("references");
        foreach (var document in ReferenceDocuments.All)
        {
            references.TryGetProperty(document.FileName, out var entry).Should().BeTrue($"{document.FileName} is recorded");
            entry.GetProperty("documentSha256").GetString().Should().Be(document.Digest(),
                $"{document.FileName} was rendered from this document; a changed document is recorded again with scripts/visual-references.py mupdf-pages");
            var pages = entry.GetProperty("pages").GetInt32();
            pages.Should().BeGreaterThan(0, $"MuPDF drew the pages of {document.FileName}");
            for (var page = 1; page <= pages; page++)
            {
                File.Exists(Path.Combine(MuPdfReferences.Directory, MuPdfReferences.PageFile(document.Name, page)))
                    .Should().BeTrue($"MuPDF's drawing of page {page} of {document.FileName} is recorded");
            }
        }
    }
}
