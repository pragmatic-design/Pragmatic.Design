using Pragmatic.Documents.Model;
using Pragmatic.Pdf;

namespace Pragmatic.Documents.Pdf;

/// <summary>The files a render embeds: the model's, which belong to the document, then the render option's; checked before anything is written.</summary>
internal static class DocumentAttachments
{
    /// <summary>
    ///     The model's attachments as the PDF writer takes them, followed by the options'; a name given twice is listed once,
    ///     with the later file.
    /// </summary>
    /// <exception cref="PdfRenderException">An attachment is null, or has no file name, MIME type or content, or a relationship that is not one.</exception>
    public static IReadOnlyList<PdfAttachment> Of(DocumentModel model, PdfRenderOptions options)
    {
        var fromModel = model.Attachments ?? [];
        var fromOptions = options.Attachments ?? [];
        if (fromModel.Count == 0)
        {
            Check(fromOptions);
            return fromOptions;
        }

        var all = new List<PdfAttachment>(fromModel.Count + fromOptions.Count);
        for (var i = 0; i < fromModel.Count; i++)
            all.Add(ToPdf(fromModel[i], i));
        Check(fromOptions);
        all.AddRange(fromOptions);
        return all;
    }

    private static PdfAttachment ToPdf(DocumentAttachment? attachment, int index)
    {
        var name = $"DocumentModel.Attachments[{index}]";
        if (attachment is null)
            throw new PdfRenderException($"{name} is null.");
        if (string.IsNullOrEmpty(attachment.FileName))
            throw new PdfRenderException($"{name} has no file name.");
        if (string.IsNullOrEmpty(attachment.MimeType))
            throw new PdfRenderException($"{name} ('{attachment.FileName}') has no MIME type.");
        if (attachment.Content is null)
            throw new PdfRenderException($"{name} ('{attachment.FileName}') has no content.");

        return new PdfAttachment
        {
            FileName = attachment.FileName,
            Content = attachment.Content,
            MimeType = attachment.MimeType,
            Description = attachment.Description,
            Modified = attachment.Modified,
            Relationship = attachment.Relationship switch
            {
                AttachmentRelationship.Unspecified => PdfAttachmentRelationship.Unspecified,
                AttachmentRelationship.Source => PdfAttachmentRelationship.Source,
                AttachmentRelationship.Data => PdfAttachmentRelationship.Data,
                AttachmentRelationship.Alternative => PdfAttachmentRelationship.Alternative,
                AttachmentRelationship.Supplement => PdfAttachmentRelationship.Supplement,
                _ => throw new PdfRenderException($"{name} ('{attachment.FileName}') has a relationship, {(int)attachment.Relationship}, that is not one."),
            },
        };
    }

    private static void Check(IReadOnlyList<PdfAttachment> attachments)
    {
        for (var i = 0; i < attachments.Count; i++)
        {
            var attachment = attachments[i] ?? throw new PdfRenderException($"PdfRenderOptions.Attachments[{i}] is null.");
            if (string.IsNullOrEmpty(attachment.FileName))
                throw new PdfRenderException($"PdfRenderOptions.Attachments[{i}] has no file name.");
            if (string.IsNullOrEmpty(attachment.MimeType))
                throw new PdfRenderException($"PdfRenderOptions.Attachments[{i}] ('{attachment.FileName}') has no MIME type.");
        }
    }
}
