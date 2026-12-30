using System.Text;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Documents.Pdf.Layout;

// Links (ISO 32000-1 §14.8.4.4.2, ISO 14289-1 §7.18.5): a stretch of linked text on a line is a Link element holding the
// text's marked content and, by an object reference, the link annotation over it; the annotation names the element back
// through the parent tree, and its Contents is the text, for a reader that lists the links of a page.
internal sealed partial class PageComposer
{
    /// <summary>Items <paramref name="from" /> to <paramref name="to" /> of a line, linked to <paramref name="href" />: a Link element under the current one.</summary>
    private void DrawLink(Line line, double x, double baseline, int from, int to, string href)
    {
        var outer = _tree.Focused;
        var link = _tree.Begin("Link", _tree.Current);
        _tree.Focus(link);
        DrawStretch(line, x, baseline, from, to);

        // From the ascent to a little under the baseline, over the stretch.
        var pdfBaseline = Geometry.Height - baseline;
        var size = line.Items[from].Style.FontSize;
        var left = x + line.Offsets[from];
        var right = x + line.Offsets[to - 1] + line.Items[to - 1].Width;
        var (annotation, key) = _tree.Annotate(link);
        Links.Add(new PageLink(href, left, pdfBaseline - size * 0.25, right, pdfBaseline + size * 0.75, Text(line, from, to), annotation, key));

        _tree.Focus(outer);
        _tree.End(link);
    }

    private static string Text(Line line, int from, int to)
    {
        var text = new StringBuilder();
        for (var i = from; i < to; i++)
            text.Append(line.Items[i].Text);
        return text.ToString().Trim();
    }

    /// <summary>The page's link annotations, each in the object its Link element lists; the page's tab order follows the structure.</summary>
    private void WriteLinks(PdfDocumentWriter document, PdfDictionary page)
    {
        if (Links.Count == 0)
            return;
        var annotations = new PdfArray(Links.Count);
        foreach (var link in Links)
        {
            var annotation = new PdfDictionary()
                .Set("Type", "Annot")
                .Set("Subtype", "Link")
                .Set("Rect", PdfArray.OfNumbers(link.Left, link.Bottom, link.Right, link.Top))
                .Set("Border", PdfArray.OfNumbers(0, 0, 0))
                .Set("F", 4) // printable, as PDF/A asks of every annotation
                .Set("StructParent", link.Key)
                .SetText("Contents", link.Text.Length > 0 ? link.Text : link.Href);
            if (link.Href.StartsWith('#'))
                annotation.Set("Dest", new PdfString(Encoding.UTF8.GetBytes(link.Href[1..]))); // a named destination, resolved at the end
            else
                annotation.Set("A", new PdfDictionary().Set("S", "URI").Set("URI", new PdfString(Encoding.UTF8.GetBytes(link.Href))));
            document.File.Write(link.Annotation, annotation);
            annotations.Add(link.Annotation);
        }

        page.Set("Annots", annotations);
        page.Set("Tabs", "S"); // the order of the structure, as PDF/UA asks of a page with annotations
    }
}
