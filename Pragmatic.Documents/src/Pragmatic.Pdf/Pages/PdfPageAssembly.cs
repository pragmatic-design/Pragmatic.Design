using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Pdf.Pages;

/// <summary>
///     Documents built from the pages of existing files: merge, split, page count. The new file holds
///     the pages' object graphs, renumbered and pruned to what the pages reach, with the first source's
///     information and viewer settings, the outlines joined, and the named destinations kept where their
///     pages are.
/// </summary>
internal static partial class PdfPageAssembly
{
    public static int PageCount(ReadOnlyMemory<byte> pdf) => PdfDocumentReader.Open(pdf).PageCount;

    /// <summary>Every page of every source, in order, as one document.</summary>
    public static void MergeTo(Stream output, IReadOnlyList<ReadOnlyMemory<byte>> pdfs)
    {
        if (pdfs.Count == 0)
            throw new ArgumentException("At least one PDF is required.", nameof(pdfs));
        var selection = new List<(PdfDocumentReader Reader, int Page)>();
        foreach (var pdf in pdfs)
        {
            var reader = PdfDocumentReader.Open(pdf);
            for (var n = 1; n <= reader.PageCount; n++)
                selection.Add((reader, n));
        }

        Build(output, selection, joinOutlines: true);
    }

    /// <summary>The pages <paramref name="fromPage" /> to <paramref name="toPage" />, one-based and inclusive, as a document of their own.</summary>
    public static void SplitTo(Stream output, ReadOnlyMemory<byte> pdf, int fromPage, int toPage) =>
        SplitTo(output, PdfDocumentReader.Open(pdf), fromPage, toPage);

    /// <summary>The split of a file already open, for a caller that checked the range against its page count first.</summary>
    public static void SplitTo(Stream output, PdfDocumentReader reader, int fromPage, int toPage)
    {
        if (fromPage < 1 || toPage < fromPage || toPage > reader.PageCount)
            throw new ArgumentOutOfRangeException(nameof(fromPage), $"Pages {fromPage} to {toPage} are not within 1 to {reader.PageCount}.");
        var selection = new List<(PdfDocumentReader Reader, int Page)>(toPage - fromPage + 1);
        for (var n = fromPage; n <= toPage; n++)
            selection.Add((reader, n));
        Build(output, selection, joinOutlines: false);
    }

    /// <summary>The pages chosen, from one source or several, in the order given, as one document, the sources' outlines joined.</summary>
    public static void AssembleTo(Stream output, List<(PdfDocumentReader Reader, int Page)> pages) => Build(output, pages, joinOutlines: true);

    private static void Build(Stream output, List<(PdfDocumentReader Reader, int Page)> pages, bool joinOutlines)
    {
        using var writer = new PdfDocumentWriter(output);
        var copier = new PdfObjectCopier(writer.File);
        var sources = new List<PdfDocumentReader>();
        foreach (var (reader, _) in pages)
        {
            if (!sources.Contains(reader))
                sources.Add(reader);
        }

        // At most every object of every source is copied: the bound the copier's tables are sized for.
        var objects = 0;
        foreach (var source in sources)
            objects += source.HighestObjectNumber;
        copier.Reserve(objects);

        // The pages are mapped before anything is copied, so annotations and destinations that point
        // at them land on the copies instead of dragging a second copy of the page in.
        var targets = new List<(PdfDocumentReader Reader, PdfPage Page, PdfReference Target)>(pages.Count);
        foreach (var (reader, n) in pages)
        {
            var page = reader.Pages[n - 1];
            var target = writer.File.Allocate();
            if (!copier.IsMapped(reader, page.Reference))
                copier.MapExternally(reader, page.Reference, target);
            targets.Add((reader, page, target));
        }

        foreach (var (reader, page, target) in targets)
        {
            var flattened = page.Flattened();
            flattened.Remove("Parent");
            writer.AddPage(target, (PdfDictionary)copier.Copy(reader, flattened));
        }

        var first = sources[0];
        PdfDictionary? info = first.Info is { } sourceInfo ? (PdfDictionary)copier.Copy(first, sourceInfo) : null;
        foreach (var key in CatalogSettings)
        {
            if (first.Catalog[key] is { } value)
                writer.Catalog.Set(key, copier.Copy(first, value));
        }

        CopyDestinations(writer, copier, sources);
        if (joinOutlines)
            JoinOutlines(writer, copier, sources);
        JoinForms(writer, copier, sources);

        copier.Flush();
        writer.Finish(info);
    }

    private static readonly string[] CatalogSettings = ["Lang", "PageMode", "PageLayout", "ViewerPreferences"];
}
