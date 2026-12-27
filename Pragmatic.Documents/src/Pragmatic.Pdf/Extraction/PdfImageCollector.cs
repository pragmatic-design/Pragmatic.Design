using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Extraction;

/// <summary>
///     The image XObjects of a document's pages and of the form XObjects they hold, each listed once, on the first page that
///     holds it. What a page's resources hold is what it can draw: an image in the resources and drawn by no operator is
///     listed too, as readers that list images do.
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
            Collect(reader, reader.Resolve(reader.Pages[p].Attribute("Resources")) as PdfDictionary, p + 1, result, seen, 0);
        }

        return result;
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
                    result.Add(new PdfExtractedImage(page, name.Value, stream, reader));
                    break;
                case "Form":
                    Collect(reader, reader.Get<PdfDictionary>(stream, "Resources"), page, result, seen, depth + 1);
                    break;
            }
        }
    }
}
