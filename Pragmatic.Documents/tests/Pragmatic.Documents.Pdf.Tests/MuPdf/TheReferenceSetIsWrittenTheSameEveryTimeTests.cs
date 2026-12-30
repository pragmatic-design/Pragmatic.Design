using System.Text.Json;
using Pragmatic.Documents.Pdf.Tests.Parity;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Documents.Pdf.Tests.MuPdf;

/// <summary>
///     Every document of the reference set renders to the same bytes twice under <see cref="MuPdfReferences.Options" />: what
///     MuPDF drew is a drawing of exactly those bytes.
/// </summary>
/// <remarks>
///     With <c>PRAGMATIC_MUPDF_INPUTS_TO</c> set to a folder, the PDFs are also written there, with <c>digests.json</c>, the
///     digest of the document each was rendered from: <c>scripts/visual-references.py mupdf-pages</c> sets it, has MuPDF draw
///     the pages, and commits both. The PDFs are what the rasterizer is checked on, not what it produced.
/// </remarks>
public sealed class TheReferenceSetIsWrittenTheSameEveryTimeTests
{
    [Fact]
    public void Every_reference_document_renders_to_the_same_bytes_twice()
    {
        var target = Environment.GetEnvironmentVariable("PRAGMATIC_MUPDF_INPUTS_TO");
        var digests = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var document in ReferenceDocuments.All)
        {
            var first = PdfRenderer.Render(document.Model, document.Resources, MuPdfReferences.Options);
            var second = PdfRenderer.Render(document.Model, document.Resources, MuPdfReferences.Options);
            second.Should().Equal(first, $"{document.Name} renders to the same bytes every time");
            digests[document.FileName] = document.Digest();
            if (!string.IsNullOrEmpty(target))
            {
                System.IO.Directory.CreateDirectory(target);
                File.WriteAllBytes(Path.Combine(target, document.FileName), first);
            }
        }

        if (!string.IsNullOrEmpty(target))
            File.WriteAllText(Path.Combine(target, "digests.json"), JsonSerializer.Serialize(digests));
    }
}
