using System.Security.Cryptography;
using System.Text;
using UglyToad.PdfPig;

namespace Pragmatic.Documents.Pdf.Tests.Parity;

/// <summary>
///     The page operations compared between the engines, on the reader's fixtures: every file counted, split
///     to its first page, its last page and its whole, and merged with files of other producers. The files
///     with a user password are left out: the operations take no password.
/// </summary>
internal static class OperationCorpus
{
    private static readonly string[] Files =
    [
        "sample-managed.pdf", "typst-1000.pdf", "migradoc-1000.pdf", "invoice-builder.pdf", "invoice-pdx-e2e.pdf",
        "invoice-pdx-markup.pdf", "invoice-qr.pdf", "payslips-batch.pdf", "sample-objstm.pdf", "sample-ascii.pdf",
        "sample-rc4-40.pdf", "sample-rc4-128.pdf", "sample-aes-128.pdf", "sample-aes-256.pdf", "sample-incremental.pdf",
        "sample-shifted.pdf", "sample-no-xref.pdf", "form-pymupdf.pdf",
    ];

    private static readonly string[][] Merges =
    [
        ["typst-1000.pdf", "migradoc-1000.pdf"],
        ["invoice-builder.pdf", "invoice-qr.pdf", "payslips-batch.pdf"],
        ["sample-aes-256.pdf", "sample-objstm.pdf"],
        ["sample-rc4-40.pdf", "sample-incremental.pdf"],
        ["form-pymupdf.pdf", "sample-managed.pdf"],
        ["sample-shifted.pdf", "sample-ascii.pdf"],
    ];

    public static IReadOnlyList<OperationCase> All { get; } = Build();

    private static List<OperationCase> Build()
    {
        var cases = new List<OperationCase>();
        foreach (var file in Files)
        {
            var pages = (uint)Expected(new OperationCase("", OperationKind.Count, [file])).PageCount;
            cases.Add(new($"count {file}", OperationKind.Count, [file]));
            cases.Add(new($"split {file} 1-1", OperationKind.Split, [file], 1, 1));
            // A one-page file has one split: its first page is its last and its whole.
            if (pages > 1)
            {
                cases.Add(new($"split {file} {pages}-{pages}", OperationKind.Split, [file], pages, pages));
                cases.Add(new($"split {file} 1-{pages}", OperationKind.Split, [file], 1, pages));
            }
        }

        foreach (var files in Merges)
            cases.Add(new($"merge {string.Join(" + ", files)}", OperationKind.Merge, files));
        return cases;
    }

    public static byte[] Fixture(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    /// <summary>What the operation must give, read from the inputs by PdfPig: their pages, in the order the operation takes them.</summary>
    public static OperationOutcome Expected(OperationCase operation)
    {
        var texts = new List<string>();
        foreach (var input in operation.Inputs)
        {
            using var document = PdfDocument.Open(Fixture(input));
            var from = operation.Kind == OperationKind.Split ? (int)operation.From : 1;
            var to = operation.Kind == OperationKind.Split ? (int)operation.To : document.NumberOfPages;
            for (var n = from; n <= to; n++)
                texts.Add(Fingerprint(document.GetPage(n).Text));
        }

        return operation.Kind == OperationKind.Count ? new(texts.Count, []) : new(texts.Count, [.. texts]);
    }

    /// <summary>Runs the operation through an engine's three functions and reads the result back with PdfPig.</summary>
    public static OperationOutcome Run(
        OperationCase operation,
        Func<byte[], uint> count,
        Func<byte[], uint, uint, byte[]> split,
        Func<IReadOnlyList<byte[]>, byte[]> merge)
    {
        try
        {
            var inputs = operation.Inputs.Select(Fixture).ToArray();
            if (operation.Kind == OperationKind.Count)
                return new((int)count(inputs[0]), []);
            return Read(operation.Kind == OperationKind.Split ? split(inputs[0], operation.From, operation.To) : merge(inputs));
        }
        catch (Exception ex) when (ex is InvalidOperationException or PdfRenderException)
        {
            return OperationOutcome.Failed(ex.Message);
        }
    }

    private static OperationOutcome Read(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);
        var texts = new string[document.NumberOfPages];
        for (var n = 1; n <= texts.Length; n++)
            texts[n - 1] = Fingerprint(document.GetPage(n).Text);
        return new(texts.Length, texts);
    }

    private static string Fingerprint(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)), 0, 8);
}
