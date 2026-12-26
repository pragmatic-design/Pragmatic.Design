using System.Text.Json;
using Pragmatic.Testing.Assertions;
using Pragmatic.Testing.Visual;

namespace Pragmatic.Documents.Pdf.Tests.Parity;

/// <summary>
///     The native engine's output for each reference document, recorded before the native engine was removed:
///     every file is accounted for with its provenance, and each was rendered from the document the comparison
///     renders now.
/// </summary>
public sealed class TheNativeReferencesAreForTheseDocumentsTests
{
    internal static readonly string Directory = Path.Combine(AppContext.BaseDirectory, "References", "Native");

    [Fact]
    public void EveryReference_IsListedWithItsProvenance_AndWasRenderedFromTheDocumentComparedToday()
    {
        ReferenceManifest.AssertComplete(Directory);
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(Directory, ReferenceManifest.FileName)));
        var references = manifest.RootElement.GetProperty("references");
        foreach (var document in ReferenceDocuments.All)
        {
            references.TryGetProperty(document.FileName, out var entry).Should().BeTrue($"{document.FileName} is recorded");
            entry.GetProperty("documentSha256").GetString().Should().Be(document.Digest(),
                $"{document.FileName} was recorded from this document; a changed document needs the native engine to record it again, and the native engine is gone");
        }
    }
}
