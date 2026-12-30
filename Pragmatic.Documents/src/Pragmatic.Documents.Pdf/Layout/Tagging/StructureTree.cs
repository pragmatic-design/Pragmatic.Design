using System.Buffers;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Documents.Pdf.Layout.Tagging;

/// <summary>
///     The structure tree of a rendered file (ISO 32000-1 §14.7), built as the layout goes: the blocks open and close
///     elements under one Document element, the page composer asks for an MCID for what it paints, and each page's list of
///     the elements its MCIDs belong to is written as the page closes, into the parent tree.
/// </summary>
/// <remarks>
///     <para>
///         A heading is placed where the block after it starts, when that block's element is already open: it goes in as
///         an interjection, under the element below the open elements that have no content yet, so it lands before that
///         block in the tree as it does on the page.
///     </para>
///     <para>
///         What the tree holds does not grow with the document: an element is written as it closes and its object goes
///         back to a pool, and a page's list of parents is written as the page closes. Only the parent tree's index, two
///         numbers a page, stays to the end.
///     </para>
/// </remarks>
internal sealed class StructureTree(PdfFileWriter file)
{
    private readonly PdfReference _root = file.Allocate();
    private readonly StructureElement _document = new("Document", null, null, 0);
    private readonly List<StructureElement> _open = [];
    private readonly Stack<StructureElement> _free = new();
    private readonly List<(int Key, int Array)> _parentTree = [];
    private readonly List<int> _pageParents = [];
    private StructureElement? _interjection;
    private int _nextId = 1;
    private int _pageKey = -1;
    private PdfReference _page;

    /// <summary>The element what is painted now belongs to.</summary>
    public StructureElement Current => _interjection ?? (_open.Count > 0 ? _open[^1] : _document);

    /// <summary>Opens an element under the current one.</summary>
    public void Open(string type, string? alt = null) => _open.Add(Create(type, Current, alt));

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
        _interjection = Create(type, below > 0 ? _open[below - 1] : _document, null);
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
        _pageParents.Clear();
        return ++_pageKey;
    }

    /// <summary>The next MCID on the page, for content of <paramref name="element" />, which joins the tree if it had not.</summary>
    public int Mark(StructureElement element)
    {
        element.Attach(file);
        var mcid = _pageParents.Count;
        _pageParents.Add(element.Reference!.Value.Number);
        element.Own(_page, mcid);
        return mcid;
    }

    /// <summary>Writes the page's entry in the parent tree: the element of each of its MCIDs, in order.</summary>
    public void EndPage()
    {
        var array = file.Allocate();
        var output = file.BeginDirectObject(array);
        output.Write("["u8);
        for (var i = 0; i < _pageParents.Count; i++)
        {
            if (i > 0)
                output.Write(" "u8);
            StructureElement.WriteReference(output, _pageParents[i]);
        }

        output.Write("]"u8);
        file.EndDirectObject();
        _parentTree.Add((_pageKey, array.Number));
    }

    /// <summary>Writes the Document element and the tree's root; the caller puts the root in the catalog.</summary>
    public PdfReference Finish()
    {
        while (_open.Count > 0)
            Close();
        var nums = new PdfArray(_parentTree.Count * 2);
        foreach (var (key, array) in _parentTree)
            nums.Add(key).Add(new PdfReference(array));
        var root = new PdfDictionary().Set("Type", "StructTreeRoot")
            .Set("ParentTree", new PdfDictionary().Set("Nums", nums))
            .Set("ParentTreeNextKey", _pageKey + 1);
        if (_document.Attached)
        {
            _document.Write(file, _root);
            root.Set("K", _document.Reference!.Value);
        }

        file.Write(_root, root);

        // Every element is written: their arrays go back to the pool for the next file.
        _document.Release();
        while (_free.TryPop(out var element))
            element.Release();
        return _root;
    }

    private StructureElement Create(string type, StructureElement parent, string? alt)
    {
        var id = _nextId++;
        if (!_free.TryPop(out var element))
            return new StructureElement(type, parent, alt, id);
        element.Reset(type, parent, alt, id);
        return element;
    }

    private void Finish(StructureElement element)
    {
        if (element.Attached)
            element.Write(file, element.Parent?.Reference ?? _root);
        _free.Push(element);
    }
}
