using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Documents.Pdf.Layout.Tagging;

/// <summary>
///     One element of the structure tree (ISO 32000-1 §14.7.2): its standard type, and the content it owns in order, the
///     elements under it and the marked-content sequences on the pages. It joins the tree only when it first gets content,
///     so an element that ends empty is never written, and is written once it closes, when its content is complete.
/// </summary>
internal sealed class StructureElement(string type, StructureElement? parent, string? alt = null)
{
    // An element under this one, or a marked-content sequence: its page and MCID.
    private readonly List<(StructureElement? Element, PdfReference Page, int Mcid)> _kids = [];

    public string Type { get; } = type;

    public StructureElement? Parent { get; } = parent;

    /// <summary>The object it is written as; null until it joins the tree.</summary>
    public PdfReference? Reference { get; private set; }

    public bool Attached => Reference is not null;

    // The page of its first marked-content sequence: its /Pg, against which a sequence on the same page is a bare MCID.
    private PdfReference? _page;

    /// <summary>Joins the tree, its ancestors first, each listed in its parent's content where it starts.</summary>
    public void Attach(PdfFileWriter file)
    {
        if (Attached)
            return;
        if (Parent is not null)
        {
            Parent.Attach(file);
            Parent._kids.Add((this, default, 0));
        }

        Reference = file.Allocate();
    }

    /// <summary>Records a marked-content sequence on <paramref name="page" /> as the next piece of this element's content.</summary>
    public void Own(PdfReference page, int mcid)
    {
        _page ??= page;
        _kids.Add((null, page, mcid));
    }

    /// <summary>Writes the element, which must have joined the tree, with the object of its parent, or of the tree's root for the topmost.</summary>
    public void Write(PdfFileWriter file, PdfReference parent)
    {
        var kids = new PdfArray(_kids.Count);
        foreach (var (element, page, mcid) in _kids)
        {
            if (element is not null)
                kids.Add(element.Reference!.Value);
            else if (page == _page)
                kids.Add(mcid);
            else
                kids.Add(new PdfDictionary().Set("Type", "MCR").Set("Pg", page).Set("MCID", mcid));
        }

        var dictionary = new PdfDictionary().Set("Type", "StructElem").Set("S", Type).Set("P", parent).Set("K", kids);
        if (_page is { } first)
            dictionary.Set("Pg", first);
        if (alt is not null)
            dictionary.SetText("Alt", alt);
        file.Write(Reference!.Value, dictionary);
    }
}
