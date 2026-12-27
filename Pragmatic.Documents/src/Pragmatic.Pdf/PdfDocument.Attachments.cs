using Pragmatic.Pdf.Archive;
using Pragmatic.Result;

namespace Pragmatic.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>The files embedded in the document, in name order, with their content; the edits made counted.</summary>
    /// <returns>The files, or the part of the file that could not be read.</returns>
    public Result<IReadOnlyList<PdfAttachment>, PdfReadError> ReadAttachments()
        => Guarded<IReadOnlyList<PdfAttachment>>(() => AttachmentEditor.Read(Session()));

    /// <summary>
    ///     Embeds files in the document, each listed under its name and associated with the document (<c>/AF</c>), the files
    ///     already there kept. A file of a name already taken replaces it in the list. An encrypted document embeds them under
    ///     its own key.
    /// </summary>
    /// <param name="attachments">The files.</param>
    /// <param name="now">The modification date of a file that states none; the current time when null.</param>
    /// <returns>Nothing, or the part of the file that could not be read; the document is then as it was.</returns>
    /// <exception cref="ArgumentException"><paramref name="attachments" /> is empty, or a file has no name or no MIME type.</exception>
    public VoidResult<PdfReadError> AddAttachments(IReadOnlyList<PdfAttachment> attachments, DateTimeOffset? now = null)
    {
        ArgumentNullException.ThrowIfNull(attachments);
        if (attachments.Count == 0)
            throw new ArgumentException("At least one attachment is required.", nameof(attachments));
        foreach (var attachment in attachments)
        {
            ArgumentNullException.ThrowIfNull(attachment, nameof(attachments));
            if (string.IsNullOrEmpty(attachment.FileName))
                throw new ArgumentException("An attachment needs a file name.", nameof(attachments));
            if (string.IsNullOrEmpty(attachment.MimeType))
                throw new ArgumentException($"The attachment '{attachment.FileName}' needs a MIME type.", nameof(attachments));
        }

        var moment = now ?? DateTimeOffset.UtcNow;
        return Guarded(() => AttachmentEditor.Add(Session(), attachments, moment));
    }
}
