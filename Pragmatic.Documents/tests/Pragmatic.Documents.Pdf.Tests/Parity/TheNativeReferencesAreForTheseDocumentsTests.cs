using System.Text.Json;
using System.Text.Json.Nodes;
using Pragmatic.Testing.Assertions;
using Pragmatic.Testing.Visual;

namespace Pragmatic.Documents.Pdf.Tests.Parity;

/// <summary>
///     The native engine's output for each reference document, recorded while it still shipped: every file is
///     accounted for with its provenance, and each was rendered from the document the comparison renders now.
/// </summary>
/// <remarks>
///     With <c>PRAGMATIC_RECORD_NATIVE_PDF</c> naming the source <c>References/Native</c> directory, the test
///     renders each document through the native engine and writes the files and their manifest there instead.
/// </remarks>
public sealed class TheNativeReferencesAreForTheseDocumentsTests
{
    private const string RecordVariable = "PRAGMATIC_RECORD_NATIVE_PDF";

    internal static readonly string Directory = Path.Combine(AppContext.BaseDirectory, "References", "Native");

    [Fact]
    public void EveryReference_IsListedWithItsProvenance_AndWasRenderedFromTheDocumentComparedToday()
    {
        var directory = Directory;
        if (Environment.GetEnvironmentVariable(RecordVariable) is { Length: > 0 } target)
        {
            Record(target);
            directory = target;
        }

        ReferenceManifest.AssertComplete(directory);
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, ReferenceManifest.FileName)));
        var references = manifest.RootElement.GetProperty("references");
        foreach (var document in ReferenceDocuments.All)
        {
            references.TryGetProperty(document.FileName, out var entry).Should().BeTrue($"{document.FileName} is recorded");
            entry.GetProperty("documentSha256").GetString().Should().Be(document.Digest(),
                $"{document.FileName} was recorded from this document; a changed document needs the native engine to record it again, and the native engine is gone");
        }
    }

    private static void Record(string target)
    {
        var references = new JsonObject();
        var date = DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        foreach (var document in ReferenceDocuments.All)
        {
            File.WriteAllBytes(Path.Combine(target, document.FileName), NativeEngine.Render(document.Model, document.Resources));
            references[document.FileName] = new JsonObject
            {
                ["origin"] = "Pragmatic.Documents.Pdf's native renderer, rendering the reference document of the same name in tests/Pragmatic.Documents.Pdf.Tests/Parity/ReferenceDocuments.cs",
                ["licence"] = "MIT (this repository); the embedded Noto Sans subsets are under the SIL Open Font License 1.1",
                ["producedBy"] = Environment.GetEnvironmentVariable("PRAGMATIC_RECORD_NATIVE_PDF_BY") ?? "pragmatic-pdf (Typst 0.13, typst-pdf 0.13)",
                ["date"] = date,
                ["documentSha256"] = document.Digest(),
            };
        }

        var manifest = new JsonObject { ["references"] = references };
        File.WriteAllText(Path.Combine(target, ReferenceManifest.FileName), manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
    }
}
