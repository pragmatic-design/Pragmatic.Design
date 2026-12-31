using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Rendering;

namespace Pragmatic.Pdf.Extraction;

/// <summary>
///     The image XObjects of a document's pages and of the form XObjects they hold, each listed once, on the first page that
///     holds it. What a page's resources hold is what it can draw: an image in the resources and drawn by no operator is
///     listed too, as readers that list images do. The inline images of each page's content, and of the forms it holds,
///     follow, in the order the content shows them.
/// </summary>
internal static class PdfImageCollector
{
    private const int MaxFormDepth = 12;

    public static List<PdfExtractedImage> Collect(PdfDocumentReader reader, int? onlyPage)
    {
        var result = new List<PdfExtractedImage>();
        var seen = new HashSet<PdfReference>();
        for (var p = 0; p < reader.PageCount; p++)
        {
            if (onlyPage is { } only && only != p + 1)
                continue;
            reader.Budget.CheckTime();
            var resources = reader.Resolve(reader.Pages[p].Attribute("Resources")) as PdfDictionary;
            Collect(reader, resources, p + 1, result, seen, 0);
            Inline(reader, PdfPageContent.Read(reader, reader.Pages[p]), resources, p + 1, result);
        }

        return result;
    }

    // The inline images of one content stream, in the order it shows them.
    private static void Inline(PdfDocumentReader reader, ReadOnlyMemory<byte> content, PdfDictionary? resources, int page, List<PdfExtractedImage> result)
    {
        var data = content.Span;
        var parser = new PdfObjectParser(content, reader);
        var position = 0;
        while (true)
        {
            var lexer = new PdfLexer(data, position);
            var token = lexer.Next();
            if (token.Kind == PdfTokenKind.EndOfInput)
                return;
            if (token.Kind != PdfTokenKind.Keyword)
            {
                parser.Parse(ref position); // an operand, skipped whole so a string holding "BI" is not taken for one
                continue;
            }

            position = lexer.Position;
            if (!lexer.KeywordIs(token, "BI"u8))
                continue;
            position = InlineImageReader.Read(reader, content, position, resources, out var image);
            if (image is not null)
                result.Add(new PdfExtractedImage(page, "", image, reader, resources, inline: true));
        }
    }

    private static void Collect(PdfDocumentReader reader, PdfDictionary? resources, int page, List<PdfExtractedImage> result, HashSet<PdfReference> seen, int depth)
    {
        if (depth > MaxFormDepth || reader.Get<PdfDictionary>(resources, "XObject") is not { } xobjects)
            return;
        foreach (var (name, value) in xobjects.Entries)
        {
            if (value is PdfIndirect indirect && !seen.Add(indirect.Reference))
                continue;
            if (reader.Resolve(value) is not PdfStream stream)
                continue;
            switch (reader.Get<PdfName>(stream, "Subtype")?.Value)
            {
                case "Image":
                    result.Add(new PdfExtractedImage(page, name.Value, stream, reader, resources));
                    break;
                case "Form":
                    var formResources = reader.Get<PdfDictionary>(stream, "Resources") ?? resources;
                    Collect(reader, formResources, page, result, seen, depth + 1);
                    Inline(reader, stream.Decode(), formResources, page, result);
                    break;
            }
        }
    }
}
