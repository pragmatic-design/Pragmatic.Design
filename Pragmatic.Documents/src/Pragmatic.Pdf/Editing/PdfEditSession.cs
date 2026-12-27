using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Pdf.Editing;

/// <summary>
///     The edits made to an opened file and not yet saved: its pages in their current order, each a dictionary of its own, and
///     the objects the edits added. Saving writes them as one incremental update after the original bytes, which stay as they
///     were; a page order that changed is written as a new page tree of one level.
/// </summary>
internal sealed class PdfEditSession
{
    private PdfIncrementalUpdate? _update;
    private PdfPageInfo[]? _infos;

    public PdfEditSession(PdfDocumentReader reader)
    {
        Reader = reader;
        var pages = reader.Pages;
        Pages = new List<PdfPageEntry>(pages.Count);
        foreach (var page in pages)
            Pages.Add(new PdfPageEntry(page.Reference, page.Flattened()));
    }

    public PdfDocumentReader Reader { get; }

    /// <summary>The pages in their current order.</summary>
    public List<PdfPageEntry> Pages { get; }

    /// <summary>Whether pages were moved, removed or added, so saving writes the page tree.</summary>
    public bool OrderChanged { get; private set; }

    /// <summary>Whether anything was edited.</summary>
    public bool HasChanges => OrderChanged || _update is not null || Pages.Exists(static p => p.Changed);

    /// <summary>
    ///     The update the edits write their new objects into, made on the first one. Over a repaired file it is one that can
    ///     only be read back and rewritten, which is how such a file is saved.
    /// </summary>
    public PdfIncrementalUpdate Update => _update ??= new PdfIncrementalUpdate(Reader, toRewrite: Reader.WasRepaired);

    /// <summary>The value an object stands for, whether the file holds it or an edit added it.</summary>
    public PdfObject? Resolve(PdfObject? value)
        => value is PdfIndirect indirect && _update is not null && _update.TryGet(indirect.Reference.Number, out var added)
            ? added
            : Reader.Resolve(value);

    public T? Get<T>(PdfDictionary? dictionary, string key) where T : PdfObject => dictionary is null ? null : Resolve(dictionary[key]) as T;

    /// <summary>The object a reference names, whether the file holds it or an edit replaced or added it.</summary>
    public PdfObject? Lookup(PdfReference reference) => Resolve(new PdfIndirect(reference));

    /// <summary>The catalog as the edits left it: the file's, or the copy an edit wrote in its place.</summary>
    public PdfDictionary Catalog => Resolve(Reader.Trailer["Root"]) as PdfDictionary ?? Reader.Catalog;

    /// <summary>Writes <paramref name="catalog" /> in place of the document's catalog.</summary>
    /// <exception cref="PdfReadException">The trailer names no catalog object to replace.</exception>
    public void ReplaceCatalog(PdfDictionary catalog)
    {
        if (Reader.Trailer["Root"] is not PdfIndirect root)
            throw new PdfReadException("The trailer names no catalog object, so the catalog cannot be written again.");
        Update.Set(root.Reference, catalog);
    }

    /// <summary>The page numbered <paramref name="number" />, from 1.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The document has no such page.</exception>
    public PdfPageEntry Page(int number, string parameter)
    {
        if (number < 1 || number > Pages.Count)
            throw new ArgumentOutOfRangeException(parameter, number, $"The document has {Pages.Count} pages.");
        return Pages[number - 1];
    }

    /// <summary>The pages named, all of them when <paramref name="numbers" /> is null.</summary>
    public List<PdfPageEntry> Select(IReadOnlyList<int>? numbers, string parameter)
    {
        if (numbers is null)
            return [.. Pages];
        var chosen = new List<PdfPageEntry>(numbers.Count);
        foreach (var number in numbers)
            chosen.Add(Page(number, parameter));
        return chosen;
    }

    /// <summary>Makes <paramref name="pages" /> the document's pages, in that order.</summary>
    public void Reorder(List<PdfPageEntry> pages)
    {
        Pages.Clear();
        Pages.AddRange(pages);
        OrderChanged = true;
        Touched();
    }

    /// <summary>Marks a page as changed, so the page infos are read again.</summary>
    public void Changed(PdfPageEntry page)
    {
        page.Changed = true;
        Touched();
    }

    public PdfPageInfo[] PageInfos()
    {
        if (_infos is null)
        {
            var infos = new PdfPageInfo[Pages.Count];
            for (var i = 0; i < infos.Length; i++)
                infos[i] = PdfPageInfoReader.Read(i + 1, Pages[i].Dictionary, Resolve);
            _infos = infos;
        }

        return _infos;
    }

    /// <summary>The original file followed by the update holding the edits.</summary>
    public void WriteTo(Stream output)
    {
        var update = Update;
        if (OrderChanged)
        {
            var tree = PageTree(update);
            var kids = new PdfArray(Pages.Count);
            foreach (var page in Pages)
            {
                page.Dictionary.Set("Parent", tree);
                kids.Add(page.Reference);
                update.Set(page.Reference, page.Dictionary);
            }

            update.Set(tree, new PdfDictionary().Set("Type", "Pages").Set("Kids", kids).Set("Count", Pages.Count));
        }
        else
        {
            foreach (var page in Pages)
            {
                if (page.Changed)
                    update.Set(page.Reference, page.Dictionary);
            }
        }

        update.WriteTo(output);
    }

    private void Touched() => _infos = null;

    /// <summary>
    ///     The object the new page tree is written as: the catalog's own, replaced, so the catalog stays as it is and the old
    ///     tree's intermediate nodes are left unreferenced. A catalog holding its tree directly gets a new object and is copied
    ///     to point at it.
    /// </summary>
    private PdfReference PageTree(PdfIncrementalUpdate update)
    {
        // The catalog as the edits left it, so a form an edit added to it stays.
        var current = Catalog;
        if (current["Pages"] is PdfIndirect existing)
            return existing.Reference;
        var tree = update.Allocate();
        var catalog = new PdfDictionary(current.Count);
        foreach (var (key, value) in current.Entries)
            catalog.Append(key, value);
        catalog.Set("Pages", tree);
        ReplaceCatalog(catalog);
        return tree;
    }
}
