using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Rendering;
using Pragmatic.Result;

namespace Pragmatic.Pdf;

public sealed partial class PdfDocument
{
    private static readonly PdfPageRenderOptions DefaultRenderOptions = new();

    /// <summary>
    ///     A page drawn to 8-bit RGBA pixels, the edits made counted: its crop box on white, turned by its rotation, at the
    ///     options' resolution or size. Paths, clips, text, images of every filter, forms, shadings, patterns, every colour
    ///     space, blend modes, soft masks, transparency groups and optional content are drawn; annotations and form fields,
    ///     from their appearance streams, when <see cref="PdfPageRenderOptions.Annotations" /> asks. What is drawn other than
    ///     as the standard describes is listed in the documentation of PDF files.
    /// </summary>
    /// <param name="page">The page, from 1.</param>
    /// <param name="options">The size; 72 dpi when null.</param>
    /// <returns>The pixels, which the caller disposes; or the part of the file that could not be read, or a page too large for the decoded-length limit.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="page" /> is not a page of the document, or the options ask for a resolution or a size that is not
    ///     a positive number.
    /// </exception>
    public Result<PixelBuffer, PdfReadError> RenderPage(int page, PdfPageRenderOptions? options = null)
    {
        CheckPage(page);
        var chosen = options ?? DefaultRenderOptions;
        CheckRenderOptions(chosen);
        return Guarded(() =>
        {
            var reader = Current();
            return PdfPageRenderer.Render(reader, reader.Pages[page - 1], PdfPageInfoReader.Read(reader, page - 1), chosen);
        });
    }

    /// <summary>The page as <see cref="RenderPage" /> draws it, encoded as a PNG.</summary>
    /// <inheritdoc cref="RenderPage" path="/param" />
    /// <inheritdoc cref="RenderPage" path="/exception" />
    /// <returns>The PNG file, or the part of the file that could not be read.</returns>
    public Result<byte[], PdfReadError> RenderPageToPng(int page, PdfPageRenderOptions? options = null)
    {
        var rendered = RenderPage(page, options);
        if (!rendered.TryGetValue(out var pixels))
            return rendered.Error;
        using (pixels)
        {
            using var output = new MemoryStream();
            PngEncoder.Write(pixels, output);
            return output.ToArray();
        }
    }

    /// <summary>
    ///     A preview of every page, in order: each drawn to fit within a square of <paramref name="size" /> pixels, its
    ///     proportions kept, and encoded as a PNG. Each page is its own operation against the read limits, the timeout
    ///     included, so a long document is not refused for its length.
    /// </summary>
    /// <param name="size">The longest side of a preview, in pixels.</param>
    /// <param name="annotations">Whether annotations and form fields are drawn, as <see cref="PdfPageRenderOptions.Annotations" />.</param>
    /// <returns>One PNG file a page; or the part of the file that could not be read, for the first page that failed.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size" /> is not a positive number.</exception>
    public Result<IReadOnlyList<byte[]>, PdfReadError> RenderThumbnails(int size, bool annotations = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);
        var options = new PdfPageRenderOptions { Width = size, Height = size, Annotations = annotations };
        var previews = new byte[PageCount][];
        for (var page = 1; page <= previews.Length; page++)
        {
            var rendered = RenderPageToPng(page, options);
            if (!rendered.TryGetValue(out var png))
                return rendered.Error;
            previews[page - 1] = png;
        }

        return previews;
    }

    private static void CheckRenderOptions(PdfPageRenderOptions options)
    {
        if (!(options.Dpi > 0) || !double.IsFinite(options.Dpi))
            throw new ArgumentOutOfRangeException(nameof(options), options.Dpi, "The resolution is a positive number of pixels per inch.");
        if (options.Width is <= 0)
            throw new ArgumentOutOfRangeException(nameof(options), options.Width, "The width is a positive number of pixels.");
        if (options.Height is <= 0)
            throw new ArgumentOutOfRangeException(nameof(options), options.Height, "The height is a positive number of pixels.");
    }
}
