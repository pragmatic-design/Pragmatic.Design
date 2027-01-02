using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Writing;

/// <summary>
///     The document around the objects: a page tree that pages join as they are written, a catalog and
///     an information dictionary written at the end. Keeps one reference per page and nothing of the
///     pages themselves.
/// </summary>
internal sealed class PdfDocumentWriter : IDisposable
{
    private readonly PdfFileWriter _file;
    private readonly PdfReference _pagesRoot;
    private readonly List<PdfReference> _pages = [];
    private readonly PdfDictionary _catalog = new();

    /// <param name="output">Where the file goes.</param>
    /// <param name="objectStreams">How to compress the object streams every object but a stream goes into; null for a classic file.</param>
    /// <param name="version">The version the header declares: <c>1.7</c> by default.</param>
    public PdfDocumentWriter(Stream output, PdfCompression? objectStreams = null, string version = "1.7")
    {
        _file = new PdfFileWriter(output, objectStreams, version);
        // Allocated first, so every page can name its parent; written last, when the kids are known.
        _pagesRoot = _file.Allocate();
    }

    /// <summary>The object writer, for everything that is not a page: fonts, images, late-bound streams.</summary>
    public PdfFileWriter File => _file;

    public int PageCount => _pages.Count;

    /// <summary>The one-based number a page has in the document, by its reference.</summary>
    public int PageNumberOf(PdfReference page)
    {
        var index = _pages.IndexOf(page);
        return index < 0 ? throw new ArgumentException("The page is not in the document.", nameof(page)) : index + 1;
    }

    /// <summary>Adds a page dictionary (MediaBox, Contents, Resources, …); its type and parent are set here.</summary>
    public PdfReference AddPage(PdfDictionary page)
    {
        var reference = _file.Allocate();
        AddPage(reference, page);
        return reference;
    }

    /// <summary>Adds a page whose reference was allocated earlier, for a page that other objects had to point at first.</summary>
    public void AddPage(PdfReference reference, PdfDictionary page)
    {
        page.Set("Type", "Page").Set("Parent", _pagesRoot);
        _file.Write(reference, page);
        _pages.Add(reference);
    }

    /// <summary>Catalog entries beyond <c>/Type</c> and <c>/Pages</c>: outlines, names, metadata, viewer preferences.</summary>
    public PdfDictionary Catalog => _catalog;

    /// <summary>Writes the page tree, the catalog, the information dictionary and the trailer.</summary>
    public void Finish(PdfDictionary? info = null)
    {
        var kids = new PdfArray(_pages.Count);
        foreach (var page in _pages)
            kids.Add(page);
        _file.Write(_pagesRoot, new PdfDictionary()
            .Set("Type", "Pages")
            .Set("Kids", kids)
            .Set("Count", _pages.Count));

        _catalog.Set("Type", "Catalog").Set("Pages", _pagesRoot);
        var catalog = _file.WriteOnItsOwn(_catalog);
        PdfReference? infoReference = info is null ? null : _file.Write(info);
        _file.Finish(catalog, infoReference);
    }

    public void Dispose() => _file.Dispose();
}
