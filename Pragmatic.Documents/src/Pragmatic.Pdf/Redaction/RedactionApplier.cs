using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Extraction;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Pdf.Redaction;

/// <summary>
///     Applies the redaction marks of a document: each page's content redacted, forms and images with it, its areas filled
///     over; the annotations under the areas and the marks removed; the structure tree's text for what went stripped; what
///     the options ask sanitised. The result is written as a new file holding only what the document reaches, so no earlier
///     revision, replaced stream or removed object survives in it.
/// </summary>
internal static class RedactionApplier
{
    public static (byte[] File, PdfRedactionReport Report, List<PdfRedactionArea> Areas) Apply(PdfDocumentReader reader, PdfRedactionOptions options)
    {
        var session = new PdfEditSession(reader);
        var areas = RedactionMarks.Read(session);
        var context = new RedactionContext(reader, session.Update, options.RemoveHiddenLayers);
        var infos = session.PageInfos();
        var forms = new HashSet<PdfReference>();
        var mcids = new Dictionary<int, HashSet<int>>();
        for (var p = 0; p < session.Pages.Count; p++)
        {
            var pageAreas = areas.FindAll(a => a.Page == p + 1);
            if (pageAreas.Count == 0 && !options.RemoveHiddenLayers)
                continue;
            var page = session.Pages[p];
            context.BeginPage(p + 1, pageAreas);
            var resources = session.Get<PdfDictionary>(page.Dictionary, "Resources");
            var content = PdfPageContent.Read(reader, reader.Pages[p]);
            var redacted = ContentRedactor.Run(context, content, resources, PdfMatrix.Identity, 0, forms);
            if (context.Mcids.Count > 0)
                mcids[page.Reference.Number] = [.. context.Mcids];
            var overlay = RedactionOverlay.Content(pageAreas, infos[p].Rotation);
            if (redacted is null && overlay.Length == 0)
                continue;
            Replace(session, page, redacted?.Content ?? content.ToArray(), redacted is null ? resources : redacted.Resources, overlay, RedactionOverlay.NeedsFont(pageAreas));
        }

        var layers = options.RemoveHiddenLayers ? context.Layers : null;
        var (annotations, fields, _) = RedactionAnnotations.Remove(session, areas, options, layers);
        RedactionStructure.Strip(session, mcids);
        RedactionSanitizer.Apply(session, options);

        using var edited = new MemoryStream(reader.Data.Length + 4096);
        session.WriteTo(edited);
        var readBack = PdfDocumentReader.Open(edited.ToArray(), reader.Credentials, reader.Budget);
        using var output = new MemoryStream(reader.Data.Length);
        PdfRewriter.WriteTo(output, readBack, new PdfSaveOptions { StripMetadata = options.RemoveMetadata });
        var report = new PdfRedactionReport
        {
            Areas = areas.Count,
            Glyphs = context.Glyphs,
            ImagesRedacted = context.ImagesRedacted,
            ImagesRemoved = context.ImagesRemoved,
            Subpaths = context.Subpaths,
            Forms = context.Forms,
            Annotations = annotations,
            Fields = fields,
        };
        return (output.ToArray(), report, areas);
    }

    /// <summary>
    ///     Gives the page one content stream: its content, redacted, inside <c>q … Q</c> so no state it leaves reaches the
    ///     overlay, then the overlay; and resources naming what was written again and the overlay's font.
    /// </summary>
    private static void Replace(PdfEditSession session, PdfPageEntry page, byte[] content, PdfDictionary? resources, byte[] overlay, bool font)
    {
        var bytes = new byte[5 + content.Length + overlay.Length];
        "q\n"u8.CopyTo(bytes);
        content.CopyTo(bytes, 2);
        "\nQ\n"u8.CopyTo(bytes.AsSpan(2 + content.Length));
        overlay.CopyTo(bytes, 5 + content.Length);
        var stream = session.Update.AddStream(new PdfDictionary(), bytes);

        if (font)
        {
            var withFont = new PdfDictionary();
            if (resources is not null)
            {
                foreach (var (key, value) in resources.Entries)
                    withFont.Set(key.Value, value);
            }

            var fonts = new PdfDictionary();
            if (session.Get<PdfDictionary>(resources, "Font") is { } existing)
            {
                foreach (var (key, value) in existing.Entries)
                    fonts.Set(key.Value, value);
            }

            resources = withFont.Set("Font", fonts.Set(RedactionOverlay.FontName, RedactionOverlay.Font()));
        }

        page.Dictionary.Set("Contents", stream);
        if (resources is not null)
            page.Dictionary.Set("Resources", resources);
        session.Changed(page);
    }
}
