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
    // Key and object: a page's array of the elements of its MCIDs, or the element an annotation belongs to.
    private readonly List<(int Key, int Value)> _parentTree = [];
    private readonly List<int> _pageParents = [];
    private StructureElement? _interjection;
    private StructureElement? _focus;
    private int _nextId = 1;
    private int _notes;

    // The parent tree's keys: one per page, for its MCIDs, and one per annotation, for its element, in the order they are given.
    private int _nextKey;
    private int _pageKey = -1;
    private PdfReference _page;

    /// <summary>The element what is painted now belongs to.</summary>
    public StructureElement Current => _focus ?? _interjection ?? (_open.Count > 0 ? _open[^1] : _document);

    /// <summary>The element <see cref="Focus" /> made current, to give back after a nested one: a link inside a table cell.</summary>
    public StructureElement? Focused => _focus;

    /// <summary>
    ///     Whether what is painted now is an artifact whatever the current element: a table header repeated on a page the table
    ///     continues on, which a reader has already met.
    /// </summary>
    public bool Artifact { get; set; }

    /// <summary>Opens an element under the current one.</summary>
    public void Open(string type, string? alt = null) => _open.Add(Create(type, Current, alt));

    /// <summary>
    ///     Makes an element under <paramref name="parent" /> that is not opened: the caller makes it current with
    ///     <see cref="Focus" /> while it paints its content, which may be interleaved with other elements' (the cells of a row
    ///     broken across pages), and ends it with <see cref="End" />.
    /// </summary>
    public StructureElement Begin(string type, StructureElement parent) => Create(type, parent, null);

    /// <summary>Makes <paramref name="element" /> current, or, with null, gives the current element back to the open ones.</summary>
    public void Focus(StructureElement? element) => _focus = element;

    /// <summary>Writes an element made by <see cref="Begin" />; with <paramref name="evenEmpty" />, also when it got no content.</summary>
    public void End(StructureElement element, bool evenEmpty = false)
    {
        if (evenEmpty)
            element.Attach(file);
        Finish(element);
    }

    /// <summary>
    ///     Allocates an annotation on the current page and lists it as content of <paramref name="element" />, which joins the
    ///     tree if it had not; gives the annotation's object and the key its <c>/StructParent</c> names.
    /// </summary>
    public (PdfReference Annotation, int Key) Annotate(StructureElement element)
    {
        element.Attach(file);
        var annotation = file.Allocate();
        element.OwnAnnotation(annotation, _page);
        var key = _nextKey++;
        _parentTree.Add((key, element.Reference!.Value.Number));
        return (annotation, key);
    }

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
        // Below the open elements with no content yet, and below those whose children are only their own parts: a footnote
        // drawn as a page breaks inside a table goes beside the table, not between its rows.
        var below = _open.Count;
        while (below > 0 && (!_open[below - 1].Attached || HoldsOnlyItsParts(_open[below - 1].Type)))
            below--;
        _interjection = Create(type, below > 0 ? _open[below - 1] : _document, null);
        if (type == "Note")
            _interjection.SetStructureId("note-" + (++_notes).ToString(System.Globalization.CultureInfo.InvariantCulture));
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
        _pageKey = _nextKey++;
        return _pageKey;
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
        // A page's entry is added as the page closes, after the keys of its annotations: the number tree wants them in order.
        _parentTree.Sort(static (a, b) => a.Key.CompareTo(b.Key));
        var nums = new PdfArray(_parentTree.Count * 2);
        foreach (var (key, value) in _parentTree)
            nums.Add(key).Add(new PdfReference(value));
        var root = new PdfDictionary().Set("Type", "StructTreeRoot")
            .Set("ParentTree", new PdfDictionary().Set("Nums", nums))
            .Set("ParentTreeNextKey", _nextKey);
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

    // A table holds rows, a row its cells, a list its items, an item its label and body, a table of contents its items
    // (ISO 32000-1 §14.8.4.3, ISO 14289-1 §7.2): none holds a heading or a note.
    private static bool HoldsOnlyItsParts(string type) => type is "Table" or "TR" or "L" or "LI" or "TOC";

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
