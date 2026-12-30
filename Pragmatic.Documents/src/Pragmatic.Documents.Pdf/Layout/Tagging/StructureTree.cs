using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Documents.Pdf.Layout.Tagging;

/// <summary>
///     The structure tree of a rendered file (ISO 32000-1 §14.7), built as the layout goes: the blocks open and close
///     elements under one Document element, the page composer asks for an MCID for what it paints, and each page's list of
///     the elements its MCIDs belong to is written as the page closes, into the parent tree.
/// </summary>
/// <remarks>
///     A heading is placed where the block after it starts, when that block's element is already open: it goes in as an
///     interjection, under the element below the open elements that have no content yet, so it lands before that block in
///     the tree as it does on the page.
/// </remarks>
internal sealed class StructureTree(PdfFileWriter file)
{
    private readonly PdfReference _root = file.Allocate();
    private readonly StructureElement _document = new("Document", null);
    private readonly List<StructureElement> _open = [];
    private readonly PdfArray _parentTree = new();
    private StructureElement? _interjection;
    private int _pageKey = -1;
    private PdfReference _page;
    private List<PdfReference>? _pageParents;

    /// <summary>The element what is painted now belongs to.</summary>
    public StructureElement Current => _interjection ?? (_open.Count > 0 ? _open[^1] : _document);

    /// <summary>Opens an element under the current one.</summary>
    public void Open(string type, string? alt = null) => _open.Add(new StructureElement(type, Current, alt));

    /// <summary>Closes the element <see cref="Open" /> opened last, writing it if it got content.</summary>
    public void Close()
    {
        var element = _open[^1];
        _open.RemoveAt(_open.Count - 1);
        Finish(element);
    }

    /// <summary>Opens an element that goes before the open elements that have no content yet; it is current until <see cref="EndInterjection" />.</summary>
    public void BeginInterjection(string type)
    {
        if (_interjection is not null)
            throw new InvalidOperationException("An interjection is already open.");
        var below = _open.Count;
        while (below > 0 && !_open[below - 1].Attached)
            below--;
        _interjection = new StructureElement(type, below > 0 ? _open[below - 1] : _document);
    }

    public void EndInterjection()
    {
        if (_interjection is { } element)
            Finish(element);
        _interjection = null;
    }

    /// <summary>Starts a page: the key its <c>/StructParents</c> names in the parent tree.</summary>
    public int BeginPage(PdfReference page)
    {
        _page = page;
        _pageParents = [];
        return ++_pageKey;
    }

    /// <summary>The next MCID on the page, for content of <paramref name="element" />, which joins the tree if it had not.</summary>
    public int Mark(StructureElement element)
    {
        element.Attach(file);
        var mcid = _pageParents!.Count;
        _pageParents.Add(element.Reference!.Value);
        element.Own(_page, mcid);
        return mcid;
    }

    /// <summary>Writes the page's entry in the parent tree: the element of each of its MCIDs, in order.</summary>
    public void EndPage()
    {
        var parents = new PdfArray(_pageParents!.Count);
        foreach (var parent in _pageParents)
            parents.Add(parent);
        _parentTree.Add(_pageKey).Add(file.Write(parents));
        _pageParents = null;
    }

    /// <summary>Writes the Document element and the tree's root; the caller puts the root in the catalog.</summary>
    public PdfReference Finish()
    {
        while (_open.Count > 0)
            Close();
        var root = new PdfDictionary().Set("Type", "StructTreeRoot")
            .Set("ParentTree", new PdfDictionary().Set("Nums", _parentTree))
            .Set("ParentTreeNextKey", _pageKey + 1);
        if (_document.Attached)
        {
            _document.Write(file, _root);
            root.Set("K", _document.Reference!.Value);
        }

        file.Write(_root, root);
        return _root;
    }

    private void Finish(StructureElement element)
    {
        if (element.Attached)
            element.Write(file, element.Parent?.Reference ?? _root);
    }
}
