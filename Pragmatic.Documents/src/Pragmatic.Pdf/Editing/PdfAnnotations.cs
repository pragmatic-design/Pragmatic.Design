using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Editing;

/// <summary>
///     Annotations (ISO 32000-1 §12.5) on the pages of an edit: listed, added and removed. A removed annotation's dictionary
///     stays in the file, referenced by nothing, until a rewrite leaves it out.
/// </summary>
internal static class PdfAnnotations
{
    private const int FlagPrint = 4;

    public static List<PdfAnnotationInfo> Read(PdfEditSession session)
    {
        var numbers = PageNumbers(session);
        var result = new List<PdfAnnotationInfo>();
        for (var i = 0; i < session.Pages.Count; i++)
        {
            if (session.Get<PdfArray>(session.Pages[i].Dictionary, "Annots") is not { } annots)
                continue;
            for (var a = 0; a < annots.Count; a++)
            {
                if (session.Resolve(annots[a]) is PdfDictionary annotation)
                    result.Add(Info(session, annotation, i + 1, numbers));
            }
        }

        return result;
    }

    public static void Add(PdfEditSession session, IReadOnlyList<PdfAnnotation> annotations)
    {
        var count = session.Pages.Count;
        foreach (var annotation in annotations)
        {
            ArgumentNullException.ThrowIfNull(annotation, nameof(annotations));
            if (annotation.Page < 1 || annotation.Page > count)
                throw new ArgumentOutOfRangeException(nameof(annotations), annotation.Page, $"The document has {count} pages.");
            if (annotation.Kind == PdfAnnotationKind.Link && annotation.Uri is null && annotation.TargetPage is null)
                throw new ArgumentException("A link needs a Uri or a TargetPage.", nameof(annotations));
            if (annotation.Uri is { IsAbsoluteUri: false })
                throw new ArgumentException($"A link goes to an absolute address, not '{annotation.Uri}'.", nameof(annotations));
            if (annotation.TargetPage is { } target && (target < 1 || target > count))
                throw new ArgumentOutOfRangeException(nameof(annotations), target, $"The target page is not in the document of {count} pages.");
        }

        // Each page's new list is built in full before any page takes it, so a page whose annotations cannot be read leaves
        // every page as it was.
        var lists = new Dictionary<int, PdfArray>();
        foreach (var annotation in annotations)
        {
            var page = session.Pages[annotation.Page - 1];
            if (!lists.TryGetValue(annotation.Page, out var annots))
            {
                annots = new PdfArray();
                if (session.Get<PdfArray>(page.Dictionary, "Annots") is { } existing)
                {
                    for (var i = 0; i < existing.Count; i++)
                        annots.Add(existing[i]);
                }

                lists[annotation.Page] = annots;
            }

            annots.Add(session.Update.Add(Dictionary(session, annotation, page)));
        }

        foreach (var (number, annots) in lists)
        {
            var page = session.Pages[number - 1];
            page.Dictionary.Set("Annots", annots);
            session.Changed(page);
        }
    }

    public static int Remove(PdfEditSession session, Func<PdfAnnotationInfo, bool> remove)
    {
        var numbers = PageNumbers(session);
        var changes = new List<(PdfPageEntry Page, PdfArray Kept)>();
        var removed = 0;
        for (var p = 0; p < session.Pages.Count; p++)
        {
            var page = session.Pages[p];
            if (session.Get<PdfArray>(page.Dictionary, "Annots") is not { } annots)
                continue;
            var kept = new PdfArray(annots.Count);
            for (var a = 0; a < annots.Count; a++)
            {
                if (session.Resolve(annots[a]) is PdfDictionary annotation && remove(Info(session, annotation, p + 1, numbers)))
                    removed++;
                else
                    kept.Add(annots[a]);
            }

            if (kept.Count != annots.Count)
                changes.Add((page, kept));
        }

        foreach (var (page, kept) in changes)
        {
            if (kept.Count > 0)
                page.Dictionary.Set("Annots", kept);
            else
                page.Dictionary.Remove("Annots");
            session.Changed(page);
        }

        return removed;
    }

    /// <summary>The page number of each page object, so a link's destination names a page.</summary>
    private static Dictionary<int, int> PageNumbers(PdfEditSession session)
    {
        var numbers = new Dictionary<int, int>(session.Pages.Count);
        for (var i = 0; i < session.Pages.Count; i++)
            numbers.TryAdd(session.Pages[i].Reference.Number, i + 1);
        return numbers;
    }

    private static PdfAnnotationInfo Info(PdfEditSession session, PdfDictionary annotation, int page, Dictionary<int, int> numbers)
    {
        Uri? uri = null;
        int? target = null;
        if (session.Get<PdfDictionary>(annotation, "A") is { } action)
        {
            if (session.Get<PdfString>(action, "URI") is { } address && Uri.TryCreate(Text(address), UriKind.Absolute, out var parsed))
                uri = parsed;
            target = TargetOf(session, session.Resolve(action["D"]), numbers);
        }

        target ??= TargetOf(session, session.Resolve(annotation["Dest"]), numbers);
        return new PdfAnnotationInfo
        {
            Page = page,
            Subtype = session.Get<PdfName>(annotation, "Subtype")?.Value ?? "",
            Bounds = Bounds(session, session.Get<PdfArray>(annotation, "Rect")),
            Contents = session.Get<PdfString>(annotation, "Contents") is { } contents ? Text(contents) : null,
            Author = session.Get<PdfString>(annotation, "T") is { } author ? Text(author) : null,
            Uri = uri,
            TargetPage = target,
        };
    }

    private static string Text(PdfString value) => PdfTextString.Decode(value.Bytes.Span);

    /// <summary>The page an explicit destination names; null for a named destination or one outside the document.</summary>
    private static int? TargetOf(PdfEditSession session, PdfObject? destination, Dictionary<int, int> numbers)
    {
        var array = destination as PdfArray ?? (destination is PdfDictionary d ? session.Get<PdfArray>(d, "D") : null);
        return array is { Count: > 0 } && array[0] is PdfIndirect page && numbers.TryGetValue(page.Reference.Number, out var number) ? number : null;
    }

    private static PdfRectangle Bounds(PdfEditSession session, PdfArray? rect)
    {
        if (rect is not { Count: 4 })
            return default;
        Span<double> v = stackalloc double[4];
        for (var i = 0; i < 4; i++)
            v[i] = session.Resolve(rect[i]) is PdfNumber n && double.IsFinite(n.Value) ? n.Value : 0;
        return PdfRectangle.FromCorners(v[0], v[1], v[2], v[3]);
    }

    private static PdfDictionary Dictionary(PdfEditSession session, PdfAnnotation annotation, PdfPageEntry page)
    {
        var r = annotation.Bounds;
        var color = annotation.Color;
        var dictionary = new PdfDictionary()
            .Set("Type", "Annot")
            .Set("Rect", PdfArray.OfNumbers(r.Left, r.Bottom, r.Right, r.Top))
            .Set("P", page.Reference)
            .Set("F", annotation.Print ? FlagPrint : 0);
        if (annotation.Contents is { } contents)
            dictionary.SetText("Contents", contents);
        if (annotation.Author is { } author)
            dictionary.SetText("T", author);

        switch (annotation.Kind)
        {
            case PdfAnnotationKind.Link:
                dictionary.Set("Subtype", "Link").Set("Border", PdfArray.OfNumbers(0, 0, 0));
                if (annotation.Uri is { } uri)
                    dictionary.Set("A", new PdfDictionary().Set("S", "URI").SetText("URI", uri.AbsoluteUri));
                else
                    dictionary.Set("Dest", new PdfArray().Add(session.Pages[annotation.TargetPage!.Value - 1].Reference).Add(PdfNames.Of("Fit")));
                break;
            case PdfAnnotationKind.Note:
                dictionary.Set("Subtype", "Text").Set("Name", "Comment").Set("C", PdfArray.OfNumbers(color.R, color.G, color.B));
                break;
            case PdfAnnotationKind.Highlight:
                dictionary.Set("Subtype", "Highlight")
                    .Set("C", PdfArray.OfNumbers(color.R, color.G, color.B))
                    .Set("QuadPoints", PdfArray.OfNumbers(r.Left, r.Top, r.Right, r.Top, r.Left, r.Bottom, r.Right, r.Bottom));
                break;
            case PdfAnnotationKind.Rectangle:
                dictionary.Set("Subtype", "Square").Set("C", PdfArray.OfNumbers(color.R, color.G, color.B)).Set("BS", new PdfDictionary().Set("W", 1));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(annotation), annotation.Kind, "Not a kind of annotation this library adds.");
        }

        return dictionary;
    }
}
