using BenchmarkDotNet.Attributes;
using Pragmatic.Documents.Pdf;
using Pragmatic.Pdf;

namespace Pragmatic.Documents.Benchmarks;

/// <summary>
///     Text extraction on a 110-page document of other producers: the 1,000-row report as Typst wrote it (72 pages) and as
///     MigraDoc wrote it (28 pages), then Typst's first ten pages again, merged into one file. Each row opens the file and
///     reads every page, as a caller extracting a document does, so the caches of one call do not serve the next.
/// </summary>
/// <remarks>
///     The prototype this reader grew from allocated 25 MB extracting a 110-page file, a string per glyph; that file is not
///     in the repository, so this one stands for it, with the same page count and fonts embedded as subsets by two
///     different producers. <see cref="Setup" /> checks the page count and that every page gives text, so a row cannot
///     measure a refusal.
/// </remarks>
[MemoryDiagnoser]
public class ReaderBenchmarks
{
    private const int Pages = 110;
    private byte[] _document = null!;

    [GlobalSetup]
    public void Setup()
    {
        var typst = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "typst-1000.pdf"));
        var migraDoc = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "migradoc-1000.pdf"));
        _document = PdfOperations.Merge(typst, migraDoc, PdfOperations.Split(typst, 1, 10));
        var document = Open();
        if (document.PageCount != Pages)
            throw new InvalidOperationException($"The document has {document.PageCount} pages, not {Pages}.");
        var text = document.ExtractText().Value.Split('\f');
        var empty = Enumerable.Range(1, Pages).Where(p => string.IsNullOrWhiteSpace(text[p - 1])).ToList();
        if (empty.Count > 0)
            throw new InvalidOperationException("Pages without text would measure nothing: " + string.Join(", ", empty));
    }

    /// <summary>The text of every page, as one string.</summary>
    [Benchmark]
    public int ExtractText() => Open().ExtractText().Value.Length;

    /// <summary>Every page with positions: characters, words, lines and text, in content order.</summary>
    [Benchmark]
    public int ExtractPageText()
    {
        var document = Open();
        var characters = 0;
        for (var page = 1; page <= Pages; page++)
            characters += document.ExtractPageText(page).Value.Characters.Count;
        return characters;
    }

    private PdfDocument Open() => PdfDocument.Open(_document).Value;
}
