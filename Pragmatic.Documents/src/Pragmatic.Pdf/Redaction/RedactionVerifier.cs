using System.Globalization;
using Pragmatic.Pdf.Extraction;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Redaction;

/// <summary>
///     Reads a redacted file back and lists what is still under an area: a glyph the areas take, a path inside one, an image
///     whose pixels there are not its fill, an annotation over one, a redaction mark. It is the same walk the redaction made,
///     with nothing to write, so the rule that decides what goes is the rule that checks it went; the fill and text the
///     redaction drew over the areas are passed over.
/// </summary>
internal static class RedactionVerifier
{
    public static List<string> Check(PdfDocumentReader reader, IReadOnlyList<PdfRedactionArea> areas, bool removeHiddenLayers)
    {
        var context = new RedactionContext(reader, update: null, removeHiddenLayers);
        var forms = new HashSet<PdfReference>();
        for (var p = 0; p < reader.PageCount; p++)
        {
            var page = reader.Pages[p];
            var pageAreas = new List<PdfRedactionArea>();
            foreach (var area in areas)
            {
                if (area.Page == p + 1)
                    pageAreas.Add(area);
            }

            context.BeginPage(p + 1, pageAreas);
            if (pageAreas.Count > 0)
            {
                forms.Clear();
                ContentRedactor.Run(context, PdfPageContent.Read(reader, page), reader.Resolve(page.Attribute("Resources")) as PdfDictionary, PdfMatrix.Identity, 0, forms);
            }

            Annotations(reader, page, pageAreas, context);
        }

        return context.Leftovers;
    }

    private static void Annotations(PdfDocumentReader reader, PdfPage page, List<PdfRedactionArea> areas, RedactionContext context)
    {
        if (reader.Resolve(page.Dictionary["Annots"]) is not PdfArray annots)
            return;
        Span<double> v = stackalloc double[4];
        for (var i = 0; i < annots.Count; i++)
        {
            if (reader.Resolve(annots[i]) is not PdfDictionary annotation)
                continue;
            var subtype = (reader.Resolve(annotation["Subtype"]) as PdfName)?.Value;
            if (subtype == "Redact")
            {
                context.Leftover("a redaction mark");
                continue;
            }

            if (reader.Resolve(annotation["Rect"]) is not PdfArray { Count: 4 } rect)
                continue;
            for (var k = 0; k < 4; k++)
                v[k] = reader.Resolve(rect[k]) is PdfNumber n && double.IsFinite(n.Value) ? n.Value : 0;
            var bounds = PdfRectangle.FromCorners(v[0], v[1], v[2], v[3]);
            foreach (var area in areas)
            {
                if (RedactionGeometry.Overlaps(area.Bounds, bounds))
                {
                    context.Leftover(string.Create(CultureInfo.InvariantCulture, $"an annotation ({subtype ?? "no subtype"}) over an area, at ({bounds.Left:0.##}, {bounds.Bottom:0.##})"));
                    break;
                }
            }
        }
    }
}
