using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using Pragmatic.Documents.Benchmarks.Competitors;
using Pragmatic.Documents.Pdf;

namespace Pragmatic.Documents.Benchmarks;

/// <summary>
///     Page count, split and merge on files of other producers, managed against the native library they
///     replace (#851): the 1,000-row report as Typst wrote it (72 pages, a cross-reference stream) and as
///     MigraDoc wrote it (28 pages, a classic table).
/// </summary>
/// <remarks>
///     The native rows are declared first, so the default order runs them first; <c>pages-alphabetical</c> in
///     <c>Program</c> runs the same class managed first, and the two runs together say whether either side
///     gains from going second. <see cref="Setup" /> checks both engines give the same page counts first.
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
        VerifyBothEnginesAgree();
    }

    [Benchmark(Baseline = true), BenchmarkCategory("Count")]
    public uint Native_Count() => NativePageOperations.PageCount(_typst);

    [Benchmark, BenchmarkCategory("Count")]
    public uint Managed_Count() => PdfOperations.GetPageCount(_typst);

    [Benchmark(Baseline = true), BenchmarkCategory("Split")]
    public byte[] Native_Split() => NativePageOperations.Split(_typst, 10, 40);

    [Benchmark, BenchmarkCategory("Split")]
    public byte[] Managed_Split() => PdfOperations.Split(_typst, 10, 40);

    [Benchmark(Baseline = true), BenchmarkCategory("Merge")]
    public byte[] Native_Merge() => NativePageOperations.Merge([_typst, _migraDoc]);

    [Benchmark, BenchmarkCategory("Merge")]
    public byte[] Managed_Merge() => PdfOperations.Merge(_typst, _migraDoc);

    private void VerifyBothEnginesAgree()
    {
        var failures = new List<string>();
        Expect("count", Native_Count(), Managed_Count(), 72);
        Expect("split", PdfOperations.GetPageCount(Native_Split()), PdfOperations.GetPageCount(Managed_Split()), 31);
        Expect("merge", PdfOperations.GetPageCount(Native_Merge()), PdfOperations.GetPageCount(Managed_Merge()), 100);
        if (failures.Count > 0)
            throw new InvalidOperationException("The rows would measure something else: " + string.Join("; ", failures));

        void Expect(string operation, uint native, uint managed, uint pages)
        {
            if (native != pages || managed != pages)
                failures.Add($"{operation} gave {native} pages natively and {managed} managed, not {pages}");
        }
    }
}
