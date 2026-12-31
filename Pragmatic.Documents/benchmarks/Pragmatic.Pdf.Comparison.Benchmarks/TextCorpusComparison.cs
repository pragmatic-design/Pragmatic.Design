using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Pragmatic.Pdf.Comparison.Benchmarks;

/// <summary>
///     The text of every page MuPDF read of a public corpus, read again by Pragmatic.Pdf and by PdfPig and compared, for the
///     manual check of #998: <c>scripts/pdf-corpus.mjs --text</c> fetches the files, has MuPDF read them in a container, and
///     runs this on its output. PdfPig against MuPDF is the yardstick: how far apart two other readers are on the same page.
/// </summary>
internal static class TextCorpusComparison
{
    private const int ShownWorst = 60;

    public static int Run(string pdfs, string read, string report)
    {
        var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(read, "text.json"))).RootElement;
        var results = new List<TextPageResult>();
        foreach (var file in manifest.GetProperty("pages").EnumerateObject())
        {
            var path = Path.Combine(pdfs, file.Name);
            var texts = file.Value.EnumerateArray().Select(p => p.GetString() ?? "").ToList();
            results.AddRange(CompareFile(file.Name, path, texts));
        }

        File.WriteAllText(report, Report(results, manifest));
        Console.WriteLine($"{results.Count} pages compared; report in {report}");
        return 0;
    }

    private static IEnumerable<TextPageResult> CompareFile(string file, string path, List<string> mupdf)
    {
        var opened = PdfDocument.Open(File.ReadAllBytes(path), new PdfOpenOptions { Limits = PdfReadLimits.Default with { Timeout = TimeSpan.FromSeconds(20) } });
        var (pig, pigFailure) = PdfPigText.Read(path, mupdf.Count);
        if (pigFailure is not null)
            Console.WriteLine($"{file}: {pigFailure}");
        for (var page = 1; page <= mupdf.Count; page++)
        {
            var theirs = TextSimilarity.Words(mupdf[page - 1]);
            var result = new TextPageResult(file, page, theirs.Length);
            var pigWords = pig?[page - 1] is { } pigText ? TextSimilarity.Words(pigText) : null;
            if (pigWords is not null)
                result = result with { PdfPigToMupdf = TextSimilarity.Sequence(pigWords, theirs) };
            yield return opened.IsSuccess ? Ours(opened.Value, page, theirs, pigWords, result) : result with { Failure = $"not opened: {opened.Error}" };
        }
    }

    private static TextPageResult Ours(PdfDocument document, int page, string[] mupdf, string[]? pig, TextPageResult result)
    {
        try
        {
            var text = document.ExtractText(page);
            if (!text.TryGetValue(out var plain))
                return result with { Failure = $"refused: {text.Error}" };
            var ours = TextSimilarity.Words(plain);
            var columns = document.ExtractPageText(page, new PdfTextOptions { ReadingOrder = PdfReadingOrder.Columns });
            return result with
            {
                OursToMupdf = TextSimilarity.Sequence(ours, mupdf),
                OursBagToMupdf = TextSimilarity.Bag(ours, mupdf),
                OursToPdfPig = pig is null ? null : TextSimilarity.Sequence(ours, pig),
                ColumnsToMupdf = columns.TryGetValue(out var positioned) ? TextSimilarity.Sequence(TextSimilarity.Words(positioned.Text), mupdf) : null,
            };
        }
        catch (Exception e)
        {
            // A tool over files of every origin: an exception is a defect to list with the page that raised it.
            return result with { Failure = $"{e.GetType().Name}: {e.Message}" };
        }
    }

    private static string Report(List<TextPageResult> results, JsonElement manifest)
    {
        var culture = CultureInfo.InvariantCulture;
        var read = results.Where(r => r.Failure is null && r.Words > 0).ToList();
        var all = read.Where(r => r.PdfPigToMupdf is not null).ToList();
        var text = new StringBuilder();
        text.AppendLine("# Pragmatic.Pdf's text against MuPDF and PdfPig on the pdf.js corpus");
        text.AppendLine();
        text.AppendLine(culture, $"MuPDF: {manifest.GetProperty("tools").GetString()}; PdfPig 0.1.16 (ContentOrderTextExtractor); corpus: {manifest.GetProperty("corpus").GetString()}.");
        text.AppendLine("Similarity is 1 less the word edit distance over the longer word count, the text NFKC-normalised and split at white space.");
        text.AppendLine();
        text.AppendLine(culture, $"{results.Count} pages MuPDF read; {results.Count(r => r.Failure is null)} read here, {results.Count(r => r.Failure is not null)} not; {results.Count(r => r.Words == 0)} with no word in MuPDF's text, left out below.");
        text.AppendLine();
        text.AppendLine("| Pages | Pair | Mean | Median |");
        text.AppendLine("|---:|---|---:|---:|");
        Row(text, read, "ours (content order) to MuPDF", r => r.OursToMupdf);
        Row(text, read, "ours (columns) to MuPDF", r => r.ColumnsToMupdf);
        Row(text, read, "ours, word bag F1, to MuPDF", r => r.OursBagToMupdf);
        Row(text, all, "ours (content order) to PdfPig", r => r.OursToPdfPig);
        Row(text, all, "PdfPig to MuPDF", r => r.PdfPigToMupdf);
        Row(text, all, "ours (content order) to MuPDF, the same pages", r => r.OursToMupdf);
        text.AppendLine();
        text.AppendLine(culture, $"On the {all.Count} pages all three read, ours is at least as close to MuPDF as PdfPig on {all.Count(r => r.OursToMupdf >= r.PdfPigToMupdf)}.");
        text.AppendLine();
        text.AppendLine(culture, $"## Furthest from MuPDF, worst first (at most {ShownWorst})");
        text.AppendLine();
        text.AppendLine("| File | Page | Words | Ours | Columns | PdfPig to MuPDF |");
        text.AppendLine("|---|---:|---:|---:|---:|---:|");
        foreach (var r in read.OrderBy(r => r.OursToMupdf).Take(ShownWorst))
            text.AppendLine(culture, $"| {r.File} | {r.Page} | {r.Words} | {r.OursToMupdf:F3} | {r.ColumnsToMupdf:F3} | {r.PdfPigToMupdf:F3} |");
        text.AppendLine();
        text.AppendLine("## Not read here");
        text.AppendLine();
        foreach (var r in results.Where(r => r.Failure is not null))
            text.AppendLine(culture, $"- {r.File} page {r.Page}: {r.Failure}");
        return text.ToString();
    }

    private static void Row(StringBuilder text, List<TextPageResult> pages, string pair, Func<TextPageResult, double?> value)
    {
        var values = pages.Select(value).OfType<double>().Order().ToList();
        if (values.Count == 0)
            return;
        text.AppendLine(CultureInfo.InvariantCulture, $"| {values.Count} | {pair} | {values.Average():F4} | {values[values.Count / 2]:F4} |");
    }
}
