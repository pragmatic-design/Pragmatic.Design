using System.Text;
using Pragmatic.Pdf.Extraction;
using Pragmatic.Pdf.Reading;
using Pragmatic.Result;

namespace Pragmatic.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>
    ///     The text of every page, pages separated by a form feed (<c>\f</c>), the edits made counted. Each page's text is in the
    ///     order its content shows it: a space where two pieces of text leave a gap on the same baseline, a line break where
    ///     the baseline moves. Enough for search, indexing and checks; not a layout analysis, so columns read in the order the
    ///     producer wrote them.
    /// </summary>
    /// <returns>The text, or the part of the file that could not be read.</returns>
    public Result<string, PdfReadError> ExtractText() => Guarded(() =>
    {
        var reader = Current();
        var builder = new StringBuilder();
        for (var p = 0; p < reader.PageCount; p++)
        {
            if (p > 0)
                builder.Append('\f');
            AppendText(reader, reader.Pages[p], builder);
        }

        return builder.ToString();
    });

    /// <summary>The text of one page, as <see cref="ExtractText()" /> gives each page.</summary>
    /// <param name="page">The page, from 1.</param>
    /// <returns>The text, or the part of the file that could not be read.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="page" /> is not a page of the document.</exception>
    public Result<string, PdfReadError> ExtractText(int page)
    {
        CheckPage(page);
        return Guarded(() =>
        {
            var reader = Current();
            var builder = new StringBuilder();
            AppendText(reader, reader.Pages[page - 1], builder);
            return builder.ToString();
        });
    }

    /// <summary>
    ///     The text of one page with positions, the edits made counted: each character with its box, font, size, colour and
    ///     rendering mode, the words and lines they form, and the text in the reading order asked for. Coordinates are in the
    ///     page's default user space, in points, origin at the bottom left, before its <c>/Rotate</c>.
    /// </summary>
    /// <param name="page">The page, from 1.</param>
    /// <param name="options">The reading order; content order when null.</param>
    /// <returns>The page's text, or the part of the file that could not be read.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="page" /> is not a page of the document.</exception>
    public Result<PdfPageText, PdfReadError> ExtractPageText(int page, PdfTextOptions? options = null)
    {
        CheckPage(page);
        var order = options?.ReadingOrder ?? PdfReadingOrder.Content;
        return Guarded(() =>
        {
            var reader = Current();
            var builder = new PageTextBuilder();
            new ContentTextCollector(reader, builder).CollectPage(reader.Pages[page - 1]);
            return builder.Build(page, order);
        });
    }

    /// <summary>
    ///     The images the pages hold, directly or inside form XObjects, each listed once, on the first page that holds it, the
    ///     edits made counted (a stamp's image is one of them); then the inline images of each page, in content order.
    /// </summary>
    /// <param name="page">Only the images of this page, from 1; null for every page.</param>
    /// <returns>The images, or the part of the file that could not be read.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="page" /> is not a page of the document.</exception>
    public Result<IReadOnlyList<PdfExtractedImage>, PdfReadError> ExtractImages(int? page = null)
    {
        if (page is { } only)
            CheckPage(only);
        return Guarded<IReadOnlyList<PdfExtractedImage>>(() => PdfImageCollector.Collect(Current(), page));
    }

    /// <summary>
    ///     The fonts the pages use, directly, inside form XObjects and Type 3 glyphs, or in their annotations' appearances, each
    ///     listed once, on the first page that holds it, with its embedded program when the file carries one.
    /// </summary>
    /// <param name="page">Only the fonts of this page, from 1; null for every page.</param>
    /// <returns>The fonts, or the part of the file that could not be read.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="page" /> is not a page of the document.</exception>
    public Result<IReadOnlyList<PdfFontInfo>, PdfReadError> ReadFonts(int? page = null)
    {
        if (page is { } only)
            CheckPage(only);
        return Guarded<IReadOnlyList<PdfFontInfo>>(() => PdfFontCollector.Collect(Current(), page));
    }

    private static void AppendText(PdfDocumentReader reader, PdfPage page, StringBuilder builder)
    {
        var assembler = new TextAssembler(builder);
        new ContentTextCollector(reader, assembler).CollectPage(page);
        assembler.Finish();
    }

    private void CheckPage(int page)
    {
        if (page < 1 || page > PageCount)
            throw new ArgumentOutOfRangeException(nameof(page), page, $"The document has {PageCount} pages.");
    }
}
