using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using Pragmatic.Documents.Pdf;

namespace Pragmatic.Documents.Benchmarks;

/// <summary>
///     Page count, split and merge on files of other producers: the 1,000-row report as Typst wrote it (72 pages,
///     a cross-reference stream) and as MigraDoc wrote it (28 pages, a classic table).
/// </summary>
/// <remarks>
///     These rows were timed against the native library they replaced until it was removed (#851); the allocation
///     baseline now holds the managed rows alone. <see cref="Setup" /> checks each operation gives the pages
///     expected first, so a row cannot time a refusal.
/// </remarks>
[MemoryDiagnoser]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
public class PageOperationBenchmarks
{
    private byte[] _typst = null!;
    private byte[] _migraDoc = null!;

    [GlobalSetup]
    public void Setup()
    {
        _typst = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "typst-1000.pdf"));
        _migraDoc = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "migradoc-1000.pdf"));
        VerifyThePages();
    }

    [Benchmark, BenchmarkCategory("Count")]
    public uint Managed_Count() => PdfOperations.GetPageCount(_typst);

    [Benchmark, BenchmarkCategory("Split")]
    public byte[] Managed_Split() => PdfOperations.Split(_typst, 10, 40);

    [Benchmark, BenchmarkCategory("Merge")]
    public byte[] Managed_Merge() => PdfOperations.Merge(_typst, _migraDoc);

    private void VerifyThePages()
    {
        var failures = new List<string>();
        Expect("count", Managed_Count(), 72);
        Expect("split", PdfOperations.GetPageCount(Managed_Split()), 31);
        Expect("merge", PdfOperations.GetPageCount(Managed_Merge()), 100);
        if (failures.Count > 0)
            throw new InvalidOperationException("The rows would measure something else: " + string.Join("; ", failures));

        void Expect(string operation, uint managed, uint pages)
        {
            if (managed != pages)
                failures.Add($"{operation} gave {managed} pages, not {pages}");
        }
    }
}
