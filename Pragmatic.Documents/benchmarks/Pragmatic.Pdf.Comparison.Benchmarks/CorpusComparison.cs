using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Testing.Visual;

namespace Pragmatic.Pdf.Comparison.Benchmarks;

/// <summary>
///     Every page MuPDF drew of a public corpus, drawn again by Pragmatic.Pdf and compared, for the manual check of #994:
///     <c>scripts/pdf-corpus.mjs</c> fetches the files, has MuPDF draw them in a container, and runs this on its output. The
///     report lists every page below the stated SSIM, worst first, and every page this renderer did not draw.
/// </summary>
internal static class CorpusComparison
{
    /// <summary>The SSIM of luma below which a page is listed as a difference.</summary>
    private const double Stated = 0.9;

    private const int ShownBelow = 200;

    public static int Run(string pdfs, string drawn, string report)
    {
        var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(drawn, "drawn.json"))).RootElement;
        var dpi = manifest.GetProperty("dpi").GetDouble();
        var results = new List<PageResult>();
        foreach (var file in manifest.GetProperty("pages").EnumerateObject())
        {
            var bytes = File.ReadAllBytes(Path.Combine(pdfs, file.Name));
            var opened = PdfDocument.Open(bytes, new PdfOpenOptions { Limits = PdfReadLimits.Default with { Timeout = TimeSpan.FromSeconds(20) } });
            foreach (var page in file.Value.EnumerateArray().Select(p => p.GetInt32()))
                results.Add(opened.IsSuccess ? Compare(opened.Value, file.Name, page, dpi, drawn) : PageResult.Failed(file.Name, page, $"not opened: {opened.Error}"));
        }

        File.WriteAllText(report, Report(results, dpi, manifest));
        Console.WriteLine($"{results.Count} pages compared; report in {report}");
        return 0;
    }

    private static PageResult Compare(PdfDocument document, string file, int page, double dpi, string drawn)
    {
        var timer = Stopwatch.StartNew();
        try
        {
            var rendered = document.RenderPage(page, new PdfPageRenderOptions { Dpi = dpi });
            if (!rendered.TryGetValue(out var pixels))
                return PageResult.Failed(file, page, $"refused: {rendered.Error}");
            using (pixels)
            {
                using var reference = PngDecoder.Decode(File.ReadAllBytes(Path.Combine(drawn, $"{Path.GetFileNameWithoutExtension(file)}-page-{page}.png")));
                // MuPDF rounds a fractional page size up and this renderer to the nearest pixel: a pixel more on a side
                // is that rounding, and the area both drew is compared. More than one is a different page size.
                if (Math.Abs(pixels.Width - reference.Width) > 1 || Math.Abs(pixels.Height - reference.Height) > 1)
                    return PageResult.Failed(file, page, $"size {pixels.Width} x {pixels.Height}, MuPDF {reference.Width} x {reference.Height}");
                var width = Math.Min(pixels.Width, reference.Width);
                var height = Math.Min(pixels.Height, reference.Height);
                if (width < 12 || height < 12)
                    return PageResult.Failed(file, page, $"{width} x {height}: too small for SSIM");
                var ssim = Ssim.Luma(Crop(pixels.Pixels, pixels.Width, width, height), Crop(reference.Pixels, reference.Width, width, height));
                var elapsed = timer.Elapsed;
                // A page below the bound is looked at: this renderer's drawing on the left, MuPDF's on the right.
                if (ssim < Stated)
                {
                    var ours = Path.Combine(drawn, "ours");
                    Directory.CreateDirectory(ours);
                    using var pair = SideBySide(pixels, reference);
                    File.WriteAllBytes(Path.Combine(ours, $"{Path.GetFileNameWithoutExtension(file)}-page-{page}.png"), PngEncoder.Encode(pair));
                }

                return new PageResult(file, page, ssim, elapsed, null);
            }
        }
        catch (Exception e)
        {
            // A tool over files of every origin: an exception is a defect to list with the page that raised it, not a
            // reason to stop comparing the rest.
            return PageResult.Failed(file, page, $"{e.GetType().Name}: {e.Message}");
        }
    }

    private static PixelBuffer SideBySide(PixelBuffer left, PixelBuffer right)
    {
        const int Gap = 8;
        var pair = new PixelBuffer(left.Width + Gap + right.Width, Math.Max(left.Height, right.Height));
        pair.Pixels.Fill(128);
        for (var y = 0; y < left.Height; y++)
            left.Pixels.Slice(y * left.Stride, left.Stride).CopyTo(pair.Pixels.Slice(y * pair.Stride));
        for (var y = 0; y < right.Height; y++)
            right.Pixels.Slice(y * right.Stride, right.Stride).CopyTo(pair.Pixels.Slice(y * pair.Stride + (left.Width + Gap) * 4));
        return pair;
    }

    private static RgbaImage Crop(ReadOnlySpan<byte> rgba, int stride, int width, int height)
    {
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
            rgba.Slice(y * stride * 4, width * 4).CopyTo(pixels.AsSpan(y * width * 4));
        return new RgbaImage(width, height, pixels);
    }

    private static string Report(List<PageResult> results, double dpi, JsonElement manifest)
    {
        var compared = results.Where(r => r.Failure is null).OrderBy(r => r.Ssim).ToList();
        var below = compared.Where(r => r.Ssim < Stated).ToList();
        var text = new StringBuilder();
        var culture = CultureInfo.InvariantCulture;
        text.AppendLine(culture, $"# Pragmatic.Pdf against MuPDF on the pdf.js corpus");
        text.AppendLine();
        text.AppendLine(culture, $"MuPDF: {manifest.GetProperty("tools").GetString()}; corpus: {manifest.GetProperty("corpus").GetString()}; {dpi} dpi.");
        text.AppendLine();
        text.AppendLine(culture, $"{results.Count} pages MuPDF drew; {compared.Count} drawn here, {results.Count - compared.Count} not.");
        text.AppendLine(culture, $"{compared.Count - below.Count} at an SSIM of luma of {Stated} or more, {below.Count} below.");
        if (compared.Count > 0)
            text.AppendLine(culture, $"Median SSIM {compared[compared.Count / 2].Ssim:F4}; slowest page {compared.Max(r => r.Time).TotalMilliseconds:F0} ms.");
        text.AppendLine();
        text.AppendLine(culture, $"## Below {Stated}, worst first (at most {ShownBelow})");
        text.AppendLine();
        text.AppendLine("| File | Page | SSIM |");
        text.AppendLine("|---|---:|---:|");
        foreach (var result in below.Take(ShownBelow))
            text.AppendLine(culture, $"| {result.File} | {result.Page} | {result.Ssim:F4} |");
        text.AppendLine();
        text.AppendLine("## Not drawn here");
        text.AppendLine();
        foreach (var result in results.Where(r => r.Failure is not null))
            text.AppendLine(culture, $"- {result.File} page {result.Page}: {result.Failure}");
        return text.ToString();
    }
}
