using System.Diagnostics;
using Pragmatic.Documents.Model;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Documents.Pdf.Tests;

/// <summary>
///     Rendering and the page operations run on the managed engine alone: no native PDF library is copied beside
///     the engine, and none is loaded while a document is rendered, counted, split and merged.
/// </summary>
public sealed class ThePdfEngineCarriesNoNativeLibraryTests
{
    [Fact]
    public void NoNativePdfLibrary_IsBesideTheEngine()
    {
        var engineDirectory = Path.GetDirectoryName(typeof(PdfRenderer).Assembly.Location)!;

        Directory.EnumerateFiles(engineDirectory)
            .Select(Path.GetFileName)
            .Where(name => IsNativePdfLibrary(name!))
            .Should().BeEmpty();
    }

    [Fact]
    public void RenderingAndThePageOperations_LoadNoNativePdfLibrary()
    {
        var model = new DocumentBuilder()
            .Page(p => p.Heading("One", level: 1).Text("The first page."))
            .Page(p => p.Heading("Two", level: 1).Text("The second page."))
            .Build();

        var pdf = PdfRenderer.Render(model);
        var first = PdfOperations.Split(pdf, 1, 1);
        var merged = PdfOperations.Merge(first, pdf);

        PdfOperations.GetPageCount(merged).Should().Be(3u);
        LoadedNativePdfModules().Should().BeEmpty();
    }

    // The names the native library had on each platform, as built and as copied.
    private static bool IsNativePdfLibrary(string name) =>
        name.Contains("Pragmatic.Pdf.Native", StringComparison.OrdinalIgnoreCase)
        || name.Contains("pragmatic_pdf_native", StringComparison.OrdinalIgnoreCase);

    private static List<string> LoadedNativePdfModules()
    {
        using var process = Process.GetCurrentProcess();
        return process.Modules.Cast<ProcessModule>()
            .Select(module => module.ModuleName)
            .Where(IsNativePdfLibrary)
            .ToList();
    }
}
