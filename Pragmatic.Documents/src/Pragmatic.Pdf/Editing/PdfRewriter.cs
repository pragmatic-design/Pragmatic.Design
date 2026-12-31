using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Pdf.Editing;

/// <summary>
///     A document written again as a new file holding only what its catalog reaches: updates collapsed, objects nothing
///     points at left out (replaced pages, removed annotations, the old page tree's nodes), every object numbered once. The
///     file comes out plain, or encrypted under a new key when the options say so. A signature does not survive a rewrite, by
///     its nature: what it signed were the old file's bytes.
/// </summary>
internal static class PdfRewriter
{
    public static void WriteTo(Stream output, PdfDocumentReader reader, PdfSaveOptions options)
    {
        using var writer = new PdfDocumentWriter(output);
        if (options.Encryption is { } encryption)
            writer.File.UseStandardEncryption(encryption);
        else if (options.CertificateEncryption is { } certificates)
            writer.File.UseCertificateEncryption(certificates);
        var copier = new PdfObjectCopier(writer.File) { RecompressStreams = options.RecompressStreams, DeduplicateStreams = options.DeduplicateStreams };
        copier.Reserve(reader.HighestObjectNumber);

        // The pages are mapped before anything is copied, so annotations and destinations that point at them land on the
        // copies instead of dragging a second copy in.
        var targets = new List<(PdfPage Page, PdfReference Target)>(reader.PageCount);
        foreach (var page in reader.Pages)
        {
            var target = writer.File.Allocate();
            copier.MapExternally(reader, page.Reference, target);
            targets.Add((page, target));
        }

        foreach (var (page, target) in targets)
        {
            var flattened = page.Flattened();
            flattened.Remove("Parent");
            writer.AddPage(target, (PdfDictionary)copier.Copy(reader, flattened));
        }

        // Everything else the catalog carries, as it is: outlines, names, forms, metadata, output intents, viewer settings.
        foreach (var (key, value) in reader.Catalog.Entries)
        {
            if (key.Value is "Type" or "Pages")
                continue;
            if (options.StripMetadata && key.Value == "Metadata")
                continue;
            writer.Catalog.Set(key.Value, copier.Copy(reader, value));
        }

        var info = !options.StripMetadata && reader.Info is { } sourceInfo ? (PdfDictionary)copier.Copy(reader, sourceInfo) : null;
        copier.Flush();
        writer.Finish(info);
    }
}
