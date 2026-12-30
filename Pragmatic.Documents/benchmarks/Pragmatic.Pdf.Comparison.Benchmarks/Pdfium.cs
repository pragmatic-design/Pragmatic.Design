using System.Runtime.InteropServices;
using PDFiumCore;
using Pragmatic.Testing.Visual;

namespace Pragmatic.Pdf.Comparison.Benchmarks;

/// <summary>
///     A document held open by PDFium over its bytes, pinned while it is open, and its pages drawn at a resolution: on white,
///     with PDFium's default anti-aliasing and no annotations, which is how <see cref="PdfDocument.RenderPage" /> draws by
///     default.
/// </summary>
internal sealed class Pdfium : IDisposable
{
    private static bool _initialised;
    private GCHandle _pinned;
    private readonly FpdfDocumentT _document;

    public Pdfium(byte[] pdf)
    {
        if (!_initialised)
        {
            fpdfview.FPDF_InitLibrary();
            _initialised = true;
        }

        _pinned = GCHandle.Alloc(pdf, GCHandleType.Pinned);
        _document = fpdfview.FPDF_LoadMemDocument(_pinned.AddrOfPinnedObject(), pdf.Length, null)
                    ?? throw new InvalidOperationException($"PDFium cannot open the document (error {fpdfview.FPDF_GetLastError()}).");
    }

    /// <summary>Draws the page, from 0, into a bitmap PDFium allocates and frees: what the benchmark times.</summary>
    public int Render(int pageIndex, double dpi) => Draw(pageIndex, dpi, static (_, width, _) => width);

    /// <summary>Draws the page and copies it out as RGBA, for the setup's comparison.</summary>
    public RgbaImage RenderRgba(int pageIndex, double dpi) => Draw(pageIndex, dpi, ToRgba);

    private T Draw<T>(int pageIndex, double dpi, Func<FpdfBitmapT, int, int, T> read)
    {
        var page = fpdfview.FPDF_LoadPage(_document, pageIndex)
                   ?? throw new InvalidOperationException($"PDFium cannot load page {pageIndex} (error {fpdfview.FPDF_GetLastError()}).");
        try
        {
            // Points are 1/72 inch; rounded as Pragmatic.Pdf rounds a page's size in pixels.
            var width = (int)Math.Round(fpdfview.FPDF_GetPageWidthF(page) * dpi / 72.0);
            var height = (int)Math.Round(fpdfview.FPDF_GetPageHeightF(page) * dpi / 72.0);
            var bitmap = fpdfview.FPDFBitmapCreateEx(width, height, (int)FPDFBitmapFormat.BGRA, IntPtr.Zero, 0)
                         ?? throw new InvalidOperationException($"PDFium cannot allocate a {width} x {height} bitmap.");
            try
            {
                fpdfview.FPDFBitmapFillRect(bitmap, 0, 0, width, height, 0xFFFFFFFF);
                fpdfview.FPDF_RenderPageBitmap(bitmap, page, 0, 0, width, height, 0, 0);
                return read(bitmap, width, height);
            }
            finally
            {
                fpdfview.FPDFBitmapDestroy(bitmap);
            }
        }
        finally
        {
            fpdfview.FPDF_ClosePage(page);
        }
    }

    private static RgbaImage ToRgba(FpdfBitmapT bitmap, int width, int height)
    {
        var stride = fpdfview.FPDFBitmapGetStride(bitmap);
        var buffer = fpdfview.FPDFBitmapGetBuffer(bitmap);
        var row = new byte[stride];
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            Marshal.Copy(buffer + y * stride, row, 0, stride);
            for (int x = 0, i = y * width * 4; x < width; x++, i += 4)
            {
                pixels[i] = row[x * 4 + 2];
                pixels[i + 1] = row[x * 4 + 1];
                pixels[i + 2] = row[x * 4];
                pixels[i + 3] = 255;
            }
        }

        return new RgbaImage(width, height, pixels);
    }

    public void Dispose()
    {
        fpdfview.FPDF_CloseDocument(_document);
        _pinned.Free();
    }
}
