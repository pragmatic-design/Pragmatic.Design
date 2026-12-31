using System.Diagnostics;
using System.Text.Json;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using PigDocument = UglyToad.PdfPig.PdfDocument;

namespace Pragmatic.Pdf.Comparison.Benchmarks;

/// <summary>
///     PdfPig's content-order text of a file's first pages, read in a child process: on a corpus of hostile files PdfPig
///     overflows the stack on a form that draws itself, which no handler catches and which would end the whole comparison.
/// </summary>
internal static class PdfPigText
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    /// <summary>The child's side, <c>pig &lt;pdf&gt; &lt;pages&gt;</c>: prints a JSON array, a text or null per page.</summary>
    public static int Print(string pdf, int pages)
    {
        var texts = new List<string?>();
        using var document = PigDocument.Open(File.ReadAllBytes(pdf));
        for (var page = 1; page <= pages; page++)
        {
            if (page > document.NumberOfPages)
            {
                texts.Add(null);
                continue;
            }

            try
            {
                texts.Add(ContentOrderTextExtractor.GetText(document.GetPage(page)));
            }
            catch (Exception e)
            {
                // A page PdfPig cannot read loses its columns; the reason goes to the parent's report.
                Console.Error.WriteLine($"page {page}: {e.GetType().Name}: {e.Message}");
                texts.Add(null);
            }
        }

        Console.Out.Write(JsonSerializer.Serialize(texts, TextJson.Default.ListString));
        return 0;
    }

    /// <summary>The parent's side: the texts, or why there are none.</summary>
    public static (IReadOnlyList<string?>? Texts, string? Failure) Read(string pdf, int pages)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath ?? throw new InvalidOperationException("No process path."))
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.ArgumentList.Add("pig");
        start.ArgumentList.Add(pdf);
        start.ArgumentList.Add(pages.ToString(System.Globalization.CultureInfo.InvariantCulture));
        using var child = Process.Start(start) ?? throw new InvalidOperationException("PdfPig's process did not start.");
        var output = child.StandardOutput.ReadToEndAsync();
        var errors = child.StandardError.ReadToEndAsync();
        if (!child.WaitForExit(Timeout))
        {
            child.Kill(entireProcessTree: true);
            return (null, $"PdfPig did not finish in {Timeout.TotalSeconds} s");
        }

        if (child.ExitCode != 0)
            return (null, $"PdfPig ended with exit code {child.ExitCode}: {FirstLine(errors.Result)}");
        return (JsonSerializer.Deserialize(output.Result, TextJson.Default.ListString), null);
    }

    private static string FirstLine(string text) => text.Split('\n', 2)[0].Trim();
}
