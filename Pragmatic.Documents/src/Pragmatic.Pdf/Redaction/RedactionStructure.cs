using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Redaction;

/// <summary>
///     The structure tree's text for what a redaction removed (ISO 32000-1 §14.7, §14.9.3): an element whose marked content
///     lost a glyph or an image, and every element above it, is written again without its alternate description, its
///     replacement text and its expansion, which a reader of the tree would otherwise still find. An element written
///     directly inside another, not as an object of its own, is left as it is.
/// </summary>
internal static class RedactionStructure
{
    private const int MaxDepth = 256;

    private static readonly string[] TextKeys = ["Alt", "ActualText", "E"];

    /// <param name="session">The edit.</param>
    /// <param name="mcids">For each page object number, the marked-content identifiers whose content lost something.</param>
    public static void Strip(PdfEditSession session, Dictionary<int, HashSet<int>> mcids)
    {
        if (mcids.Count == 0 || session.Get<PdfDictionary>(session.Catalog, "StructTreeRoot") is not { } root)
            return;
        var path = new List<PdfObject>();
        var visited = new HashSet<PdfReference>();
        Visit(session, root["K"], page: 0, mcids, path, visited);
    }

    private static void Visit(PdfEditSession session, PdfObject? node, int page, Dictionary<int, HashSet<int>> mcids, List<PdfObject> path, HashSet<PdfReference> visited)
    {
        if (node is null || path.Count >= MaxDepth)
            return;
        if (node is PdfIndirect indirect && !visited.Add(indirect.Reference))
            return;
        switch (session.Resolve(node))
        {
            case PdfArray kids:
                for (var i = 0; i < kids.Count; i++)
                    Visit(session, kids[i], page, mcids, path, visited);
                break;
            case PdfNumber number when page != 0 && mcids.TryGetValue(page, out var set) && set.Contains((int)number.Value):
                StripPath(session, path);
                break;
            case PdfDictionary element:
                var elementPage = element["Pg"] is PdfIndirect pg ? pg.Reference.Number : page;
                if (session.Get<PdfName>(element, "Type")?.Value == "MCR")
                {
                    if (session.Resolve(element["MCID"]) is PdfNumber mcid && mcids.TryGetValue(elementPage, out var marked) && marked.Contains((int)mcid.Value))
                        StripPath(session, path);
                    break;
                }

                if (element["S"] is null)
                    break; // an object reference, or something that is no element
                path.Add(node);
                Visit(session, element["K"], elementPage, mcids, path, visited);
                path.RemoveAt(path.Count - 1);
                break;
        }
    }

    private static void StripPath(PdfEditSession session, List<PdfObject> path)
    {
        foreach (var node in path)
        {
            if (node is not PdfIndirect indirect || session.Resolve(node) is not PdfDictionary element)
                continue;
            if (Array.TrueForAll(TextKeys, key => element[key] is null))
                continue;
            var copy = new PdfDictionary();
            foreach (var (key, value) in element.Entries)
            {
                if (Array.IndexOf(TextKeys, key.Value) < 0)
                    copy.Set(key.Value, value);
            }

            session.Update.Set(indirect.Reference, copy);
        }
    }
}
