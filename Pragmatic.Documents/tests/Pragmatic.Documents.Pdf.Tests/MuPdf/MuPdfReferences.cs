namespace Pragmatic.Documents.Pdf.Tests.MuPdf;

/// <summary>
///     The reference set rendered to PDF by the managed engine, and each page of it drawn by MuPDF: the files
///     <c>scripts/visual-references.py mupdf-pages</c> commits under <c>References/MuPdf</c>, from the PDFs
///     <see cref="TheReferenceSetIsWrittenTheSameEveryTimeTests" /> writes.
/// </summary>
internal static class MuPdfReferences
{
    /// <summary>The resolution MuPDF drew the pages at, and the rasterizer draws them at to compare.</summary>
    public const double Dpi = 96;

    /// <summary>The SSIM of luma every page is held to: the issue's bound for the repository's own documents.</summary>
    public const double MinimumSsim = 0.98;

    public static readonly string Directory = Path.Combine(AppContext.BaseDirectory, "References", "MuPdf");

    /// <summary>The packaged fonts and a fixed clock: the same bytes on every machine and every run.</summary>
    public static readonly PdfRenderOptions Options = new()
    {
        PreferPackagedFonts = true,
        Now = new DateTimeOffset(2026, 12, 29, 0, 0, 0, TimeSpan.Zero),
    };

    /// <summary>The PNG MuPDF drew of a page, from 1.</summary>
    public static string PageFile(string name, int page) => $"{name}-page-{page}.png";
}
