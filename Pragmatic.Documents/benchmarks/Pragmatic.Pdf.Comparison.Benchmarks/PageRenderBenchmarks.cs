using BenchmarkDotNet.Attributes;
using Pragmatic.Testing.Visual;

namespace Pragmatic.Pdf.Comparison.Benchmarks;

/// <summary>
///     The first page of a file drawn at 150 dpi, by Pragmatic.Pdf's managed rasterizer and by PDFium, each over a document
///     opened once in the setup. The page set: a 1,000-row table as Typst and as MigraDoc wrote it (embedded fonts, text
///     on every line), the repository's invoice with a QR code drawn as vectors, and a PyMuPDF form. Before anything is
///     timed the two drawings are compared, and the setup throws when their SSIM is below <see cref="MinimumSsim" />.
/// </summary>
/// <remarks>
///     Run each method alone, in both orders (<c>--filter "*PageRender*Managed*"</c> then <c>"*PageRender*Pdfium*"</c>,
///     and again the other way round), so a machine that drifts through the run does not favour the one measured first.
///     The managed row returns the pixels as a buffer it allocates; PDFium's draws into a bitmap it allocates natively and
///     frees, which <c>[MemoryDiagnoser]</c> does not see.
/// </remarks>
[MemoryDiagnoser]
public class PageRenderBenchmarks
{
    private const double Dpi = 150;

    /// <summary>Below this the two renderers drew different pages, and timing them would compare different work.</summary>
    private const double MinimumSsim = 0.9;

    private PdfDocument _managed = null!;
    private Pdfium _pdfium = null!;
    private PdfPageRenderOptions _options = null!;

    [Params("typst-1000.pdf", "migradoc-1000.pdf", "invoice-qr.pdf", "form-pymupdf.pdf")]
    public string File { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        var bytes = System.IO.File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", File));
        _managed = PdfDocument.Open(bytes).Value;
        _pdfium = new Pdfium(bytes);
        _options = new PdfPageRenderOptions { Dpi = Dpi };
        Console.WriteLine(Verify());
    }

    [GlobalCleanup]
    public void Cleanup() => _pdfium.Dispose();

    [Benchmark(Baseline = true)]
    public int Managed()
    {
        using var pixels = _managed.RenderPage(1, _options).Value;
        return pixels.Width;
    }

    [Benchmark]
    public int Pdfium() => _pdfium.Render(0, Dpi);

    /// <summary>Both drawings of the page, compared: the line the setup prints, or an exception when they differ.</summary>
    public string Verify()
    {
        var expected = _pdfium.RenderRgba(0, Dpi);
        using var pixels = _managed.RenderPage(1, _options).Value;
        if (pixels.Width != expected.Width || pixels.Height != expected.Height)
            throw new InvalidOperationException($"{File}: Pragmatic.Pdf draws {pixels.Width} x {pixels.Height}, PDFium {expected.Width} x {expected.Height}.");
        var actual = new RgbaImage(pixels.Width, pixels.Height, pixels.Pixels.ToArray());
        var ssim = Ssim.Luma(actual, expected);
        if (ssim < MinimumSsim)
            throw new InvalidOperationException($"{File}: the two drawings have an SSIM of {ssim:F4}, below {MinimumSsim}.");
        return $"{File}: {pixels.Width} x {pixels.Height} at {Dpi} dpi, SSIM {ssim:F4} against PDFium.";
    }
}
