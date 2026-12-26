using System.Text.Json;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Documents.Pdf.Tests.Parity;

/// <summary>
///     Count, split and merge on the corpus, managed and native side by side. The managed operations give, on
///     every case, the pages PdfPig reads from the inputs; the native results, recorded before the native library
///     was removed, give them too except on the cases listed in <see cref="NativeDivergences" />, each with the
///     reason, so a case the native engine got right cannot be one the managed engine gets wrong unnoticed.
/// </summary>
public sealed class TheManagedPageOperationsMatchTheNativeOnesTests
{
    private const string FileName = "operations.json";

    /// <summary>The cases where the native engine did not give the inputs' pages, and why.</summary>
    private static readonly Dictionary<string, string> NativeDivergences = Divergences();

    private static Dictionary<string, string> Divergences()
    {
        const string Encrypted = "encrypted with an empty user password: the native engine finds no page tree, counts 0 pages, refuses every split and drops the file's pages from a merge";
        const string Damaged = "damaged (cross-reference offsets wrong, or no table at all): the native engine refuses the file; the managed reader rebuilds the cross-reference by scanning";
        var divergences = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in (string[])["sample-rc4-40.pdf", "sample-rc4-128.pdf", "sample-aes-128.pdf", "sample-aes-256.pdf"])
            Add(file, Encrypted);
        foreach (var file in (string[])["sample-shifted.pdf", "sample-no-xref.pdf"])
            Add(file, Damaged);
        divergences["merge sample-aes-256.pdf + sample-objstm.pdf"] = Encrypted;
        divergences["merge sample-rc4-40.pdf + sample-incremental.pdf"] = Encrypted;
        divergences["merge sample-shifted.pdf + sample-ascii.pdf"] = Damaged;
        return divergences;

        // Every fixture here has four pages: its count and its three splits.
        void Add(string file, string reason)
        {
            divergences[$"count {file}"] = reason;
            divergences[$"split {file} 1-1"] = reason;
            divergences[$"split {file} 4-4"] = reason;
            divergences[$"split {file} 1-4"] = reason;
        }
    }

    public static TheoryData<string> Cases() => [.. OperationCorpus.All.Select(c => c.Name)];

    [Theory]
    [MemberData(nameof(Cases))]
    public void ManagedOperation_GivesThePagesOfTheInputs(string name)
    {
        var operation = OperationCorpus.All.Single(c => c.Name == name);

        var managed = OperationCorpus.Run(operation, pdf => PdfOperations.GetPageCount(pdf), (pdf, from, to) => PdfOperations.Split(pdf, from, to), pdfs => PdfOperations.Merge([.. pdfs]));

        managed.ToString().Should().Be(OperationCorpus.Expected(operation).ToString());
    }

    [Fact]
    public void NativeResults_GaveThePagesOfTheInputs_ExceptWhereListed()
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "References", "NativeOperations");
        using var recorded = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, FileName)));
        var results = recorded.RootElement.GetProperty("cases");
        var differing = new List<string>();
        foreach (var operation in OperationCorpus.All)
        {
            results.TryGetProperty(operation.Name, out var entry).Should().BeTrue($"'{operation.Name}' was recorded; a new case has no native result, since the native library is gone");
            if (!Parse(entry).SameAs(OperationCorpus.Expected(operation)))
                differing.Add(operation.Name);
        }

        string.Join("\n", differing.Order(StringComparer.Ordinal)).Should().Be(string.Join("\n", NativeDivergences.Keys.Order(StringComparer.Ordinal)));
    }

    private static OperationOutcome Parse(JsonElement entry) =>
        entry.TryGetProperty("failure", out var failure)
            ? OperationOutcome.Failed(failure.GetString() ?? "")
            : new(entry.GetProperty("pageCount").GetInt32(), [.. entry.GetProperty("texts").EnumerateArray().Select(t => t.GetString() ?? "")]);
}
