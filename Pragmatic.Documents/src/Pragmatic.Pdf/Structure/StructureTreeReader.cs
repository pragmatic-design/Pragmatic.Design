using System.Text;
using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Extraction;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Structure;

/// <summary>
///     Walks a file's structure tree (ISO 32000-1 §14.7.2) from <c>/StructTreeRoot</c>: elements, their kids (an MCID on
///     the element's page, a marked-content reference, an object reference to an annotation, another element) and the role
///     map. An element's text is assembled from the text its page shows inside the MCIDs its subtree owns, each page read
///     once, on first need.
/// </summary>
internal sealed class StructureTreeReader
{
    private const int MaxRoleMapSteps = 32;

    private static readonly HashSet<string> StandardTypes =
    [
        "Document", "Part", "Art", "Sect", "Div", "BlockQuote", "Caption", "TOC", "TOCI", "Index", "NonStruct", "Private",
        "P", "H", "H1", "H2", "H3", "H4", "H5", "H6", "L", "LI", "Lbl", "LBody", "Table", "TR", "TH", "TD", "THead", "TBody",
        "TFoot", "Span", "Quote", "Note", "Reference", "BibEntry", "Code", "Link", "Annot", "Ruby", "RB", "RT", "RP",
        "Warichu", "WT", "WP", "Figure", "Formula", "Form",
    ];

    private readonly PdfEditSession _session;
    private readonly Dictionary<int, int> _pageNumbers;
    private readonly PdfDictionary? _roleMap;
    private readonly HashSet<PdfReference> _visited = [];
    private readonly Dictionary<int, MarkedGlyphs> _glyphs = [];
    private Dictionary<int, int>? _annotationPages;

    private StructureTreeReader(PdfEditSession session, PdfDictionary root)
    {
        _session = session;
        _pageNumbers = PdfAnnotations.PageNumbers(session);
        _roleMap = session.Get<PdfDictionary>(root, "RoleMap");
    }

    private PdfReadBudget Budget => _session.Reader.Budget;

    public static PdfStructureTree Read(PdfEditSession session)
    {
        var catalog = session.Catalog;
        var tagged = session.Get<PdfDictionary>(catalog, "MarkInfo") is { } markInfo && session.Get<PdfBoolean>(markInfo, "Marked") is { Value: true };
        var language = TextOf(session.Get<PdfString>(catalog, "Lang"));
        if (session.Get<PdfDictionary>(catalog, "StructTreeRoot") is not { } root)
            return new PdfStructureTree { IsTagged = tagged, Language = language, Elements = [] };

        var reader = new StructureTreeReader(session, root);
        var elements = new List<PdfStructureElement>();
        foreach (var kid in reader.Kids(root))
        {
            if (reader.Enter(kid) is PdfDictionary element && reader.Element(element, null, 1) is { } read)
                elements.Add(read.Element);
        }

        return new PdfStructureTree { IsTagged = tagged, Language = language, Elements = elements };
    }

    /// <summary>An element read with every piece of content its subtree owns, which its parent's text is assembled from.</summary>
    private (PdfStructureElement Element, List<PdfMarkedContent> Owned)? Element(PdfDictionary element, int? inheritedPage, int depth)
    {
        Budget.CheckDepth(depth);
        Budget.CheckTime();
        if (_session.Get<PdfName>(element, "S") is not { } type)
            return null;

        var page = PageOf(element["Pg"]) ?? inheritedPage;
        var children = new List<PdfStructureElement>();
        var content = new List<PdfMarkedContent>();
        var annotations = new List<PdfAnnotationInfo>();
        var owned = new List<PdfMarkedContent>();
        foreach (var kid in Kids(element))
        {
            switch (Enter(kid))
            {
                case PdfNumber number when page is { } on && Mcid(number) is { } mcid:
                    content.Add(new PdfMarkedContent { Page = on, Mcid = mcid });
                    break;
                case PdfDictionary reference when _session.Get<PdfName>(reference, "Type")?.Value == "MCR":
                    if (reference["Stm"] is null && (PageOf(reference["Pg"]) ?? page) is { } at && Mcid(_session.Get<PdfNumber>(reference, "MCID")) is { } id)
                        content.Add(new PdfMarkedContent { Page = at, Mcid = id });
                    break;
                case PdfDictionary reference when _session.Get<PdfName>(reference, "Type")?.Value == "OBJR":
                    if (Annotation(reference, page) is { } annotation)
                        annotations.Add(annotation);
                    break;
                case PdfDictionary child:
                    if (Element(child, page, depth + 1) is { } read)
                    {
                        children.Add(read.Element);
                        owned.AddRange(read.Owned);
                    }

                    break;
            }
        }

        owned.AddRange(content);
        return (new PdfStructureElement
        {
            Type = type.Value,
            StandardType = Standard(type.Value),
            Title = TextOf(_session.Get<PdfString>(element, "T")),
            Alt = TextOf(_session.Get<PdfString>(element, "Alt")),
            ActualText = TextOf(_session.Get<PdfString>(element, "ActualText")),
            Language = TextOf(_session.Get<PdfString>(element, "Lang")),
            Id = TextOf(_session.Get<PdfString>(element, "ID")),
            Page = page,
            Text = Assemble(owned),
            Children = children,
            Content = content,
            Annotations = annotations,
        }, owned);
    }

    /// <summary>An element's kids, as <c>/K</c> lists them: one, or an array of them.</summary>
    private IEnumerable<PdfObject> Kids(PdfDictionary element)
    {
        var k = element["K"];
        if (_session.Resolve(k) is PdfArray array)
        {
            for (var i = 0; i < array.Count; i++)
                yield return array[i];
        }
        else if (k is not null)
        {
            yield return k;
        }
    }

    /// <summary>A kid resolved, or null when it is a reference already reached: an element listed twice, or inside itself.</summary>
    private PdfObject? Enter(PdfObject kid)
    {
        if (kid is PdfIndirect indirect && !_visited.Add(indirect.Reference))
            return null;
        return _session.Resolve(kid);
    }

    private PdfAnnotationInfo? Annotation(PdfDictionary reference, int? elementPage)
    {
        if (reference["Obj"] is not PdfIndirect target || _session.Resolve(target) is not PdfDictionary annotation || annotation["Subtype"] is null)
            return null;
        var page = PageOf(reference["Pg"]) ?? PageOf(annotation["P"]) ?? AnnotationPage(target.Reference) ?? elementPage;
        return page is { } on ? PdfAnnotations.Info(_session, annotation, on, _pageNumbers) : null;
    }

    /// <summary>The page whose <c>/Annots</c> lists an annotation, for a reference that names no page.</summary>
    private int? AnnotationPage(PdfReference annotation)
    {
        if (_annotationPages is null)
        {
            _annotationPages = [];
            for (var p = 0; p < _session.Pages.Count; p++)
            {
                if (_session.Get<PdfArray>(_session.Pages[p].Dictionary, "Annots") is not { } annots)
                    continue;
                for (var a = 0; a < annots.Count; a++)
                {
                    if (annots[a] is PdfIndirect listed)
                        _annotationPages.TryAdd(listed.Reference.Number, p + 1);
                }
            }
        }

        return _annotationPages.TryGetValue(annotation.Number, out var page) ? page : null;
    }

    private string Standard(string type)
    {
        var current = type;
        for (var step = 0; step < MaxRoleMapSteps && !StandardTypes.Contains(current); step++)
        {
            if (_session.Get<PdfName>(_roleMap, current) is not { } mapped)
                break;
            current = mapped.Value;
        }

        return current;
    }

    private string Assemble(List<PdfMarkedContent> owned)
    {
        if (owned.Count == 0)
            return "";
        var builder = new StringBuilder();
        foreach (var page in owned.Select(c => c.Page).Distinct().Order())
        {
            if (builder.Length > 0)
                builder.Append('\n');
            var assembler = new TextAssembler(builder);
            Glyphs(page).AssembleInto([.. owned.Where(c => c.Page == page).Select(c => c.Mcid)], assembler);
            assembler.Finish();
        }

        return builder.ToString();
    }

    private MarkedGlyphs Glyphs(int page)
    {
        if (!_glyphs.TryGetValue(page, out var glyphs))
        {
            glyphs = new MarkedGlyphs();
            var reader = _session.Reader;
            new ContentTextCollector(reader, new TextAssembler(new StringBuilder())) { Marked = glyphs }.CollectPage(reader.Pages[page - 1]);
            _glyphs[page] = glyphs;
        }

        return glyphs;
    }

    private int? PageOf(PdfObject? value) => value is PdfIndirect page && _pageNumbers.TryGetValue(page.Reference.Number, out var number) ? number : null;

    private static int? Mcid(PdfNumber? number) => number is { Value: >= 0 and <= int.MaxValue } ? (int)number.Value : null;

    private static string? TextOf(PdfString? value) => value is null ? null : PdfTextString.Decode(value.Bytes.Span);
}
