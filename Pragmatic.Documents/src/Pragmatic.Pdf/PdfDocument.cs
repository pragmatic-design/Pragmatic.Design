using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Reading;
using Pragmatic.Result;

namespace Pragmatic.Pdf;

/// <summary>
///     An existing PDF, opened: its pages and what it says about itself, and the edits made to it until it is saved. Opening
///     reads the cross-reference data, repairs it by scanning the file when it is damaged, decrypts a file encrypted with the
///     standard security handler (RC4, AES-128, AES-256), and walks the page tree; objects are parsed on demand and kept. The
///     whole file stays in memory.
/// </summary>
/// <remarks>
///     <para>
///         A file is read within <see cref="PdfReadLimits" />, so a hostile one costs bounded memory and time: going past a
///         limit fails the open with <see cref="PdfOpenFailure.LimitExceeded" />, and an operation that reads further with a
///         <see cref="PdfReadError" />, never with a hang.
///     </para>
///     <para>
///         Edits (pages arranged, rotated, cropped, stamps, annotations, form fields) change the document in memory. <see cref="SaveIncremental()" />
///         writes them after the original bytes, which stay as they were, as a signature over them needs;
///         <see cref="Save(PdfSaveOptions?)" /> writes a new file of what the document reaches.
///     </para>
///     <para>An instance is not safe for use by several threads at once: open the file once per thread instead.</para>
/// </remarks>
/// <example>
///     <code>
/// var opened = PdfDocument.Open(File.ReadAllBytes("contract.pdf"));
/// if (!opened.TryGetValue(out var document))
///     return opened.Error.Reason;
/// document.RotatePages(90, [2]);
/// document.Stamp([new PdfStamp { Text = "Page {page} of {pages}" }]);
/// return document.SaveIncremental();
///     </code>
/// </example>
public sealed partial class PdfDocument
{
    private readonly PdfOpenOptions _options;
    private IReadOnlyList<PdfPageInfo> _openedPages;
    private PdfEditSession? _session;
    private bool _rewritten;

    private PdfDocument(PdfDocumentReader reader, IReadOnlyList<PdfPageInfo> pages, PdfMetadata metadata, PdfOpenOptions options)
    {
        Reader = reader;
        _openedPages = pages;
        Metadata = metadata;
        _options = options;
        IsEncrypted = reader.IsEncrypted;
        WasRepaired = reader.WasRepaired;
    }

    /// <summary>The number of pages, the edits made counted.</summary>
    public int PageCount => Pages.Count;

    /// <summary>The pages in order, with their boxes and rotation, as the edits made left them.</summary>
    public IReadOnlyList<PdfPageInfo> Pages => _session is null ? _openedPages : _session.PageInfos();

    /// <summary>The document information and the XMP packet, as the file was opened.</summary>
    public PdfMetadata Metadata { get; }

    /// <summary>Whether the file is encrypted. An encrypted file opened is decrypted as it is read.</summary>
    public bool IsEncrypted { get; }

    /// <summary>
    ///     What the file lets a person who opens it with the user password do; <see cref="PdfPermissions.All" /> for a file that
    ///     is not encrypted. The file states them and a viewer enforces them: this library reads and edits regardless.
    /// </summary>
    public PdfPermissions Permissions => Reader.Security is { } security ? (PdfPermissions)security.Permissions & PdfPermissions.All : PdfPermissions.All;

    /// <summary>
    ///     Whether <see cref="Save(PdfSaveOptions?)" /> may write the file without its encryption, or under a new key: a copy
    ///     like that grants every permission, so it is allowed to whoever opened the file with its owner password, and to anyone
    ///     else only when <see cref="Permissions" /> already grants them all. Always true for a file that is not encrypted.
    /// </summary>
    public bool CanRemoveEncryption => Reader.Security?.AllowsEverything ?? true;

    /// <summary>
    ///     Whether the cross-reference data was damaged and rebuilt by scanning the file for its objects. The document is then
    ///     what a reader shows, which may not be all the writer meant.
    /// </summary>
    public bool WasRepaired { get; }

    /// <summary>The reader beneath, for the operations on the file: the original's, or the rewritten file's once pages of another document were inserted.</summary>
    internal PdfDocumentReader Reader { get; private set; }

    /// <summary>Opens a file held in memory. The memory is read, never written, and must not change while the document is in use.</summary>
    /// <param name="data">The file.</param>
    /// <param name="options">The password and the limits; null for no password and <see cref="PdfReadLimits.Default" />.</param>
    /// <returns>The document, or why it did not open.</returns>
    public static Result<PdfDocument, PdfOpenError> Open(ReadOnlyMemory<byte> data, PdfOpenOptions? options = null)
    {
        options ??= new PdfOpenOptions();
        var budget = new PdfReadBudget(options.Limits);
        budget.BeginOperation();
        try
        {
            var reader = PdfDocumentReader.Open(data, new PdfCredentials(options.Password, options.Certificate), budget);
            return new PdfDocument(reader, PdfPageInfoReader.Read(reader), PdfMetadataReader.Read(reader), options);
        }
        catch (PdfReadException e)
        {
            return Refused(e, options);
        }
        catch (PdfLimitException e)
        {
            return Refused(e);
        }
        finally
        {
            budget.EndOperation();
        }
    }

    /// <summary>
    ///     Opens a file read from a stream, from its position to its end. A stream that says it is longer than
    ///     <see cref="PdfReadLimits.MaxFileSize" /> is refused before it is read. The stream is not closed.
    /// </summary>
    /// <param name="stream">The file.</param>
    /// <param name="options">The password and the limits; null for no password and <see cref="PdfReadLimits.Default" />.</param>
    /// <returns>The document, or why it did not open.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream" /> is null.</exception>
    public static Result<PdfDocument, PdfOpenError> Open(Stream stream, PdfOpenOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        options ??= new PdfOpenOptions();
        byte[] data;
        try
        {
            data = PdfStreamInput.Read(stream, options.Limits.MaxFileSize);
        }
        catch (PdfLimitException e)
        {
            return Refused(e);
        }

        return Open(data, options);
    }

    /// <summary>
    ///     Opens a file read asynchronously from a stream, from its position to its end: the form for a request body, which a
    ///     server does not let be read synchronously. The stream is not closed.
    /// </summary>
    /// <param name="stream">The file.</param>
    /// <param name="options">The password and the limits; null for no password and <see cref="PdfReadLimits.Default" />.</param>
    /// <param name="cancellationToken">Cancels the read of the stream.</param>
    /// <returns>The document, or why it did not open.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream" /> is null.</exception>
    public static async Task<Result<PdfDocument, PdfOpenError>> OpenAsync(Stream stream, PdfOpenOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        options ??= new PdfOpenOptions();
        byte[] data;
        try
        {
            data = await PdfStreamInput.ReadAsync(stream, options.Limits.MaxFileSize, cancellationToken).ConfigureAwait(false);
        }
        catch (PdfLimitException e)
        {
            return Refused(e);
        }

        return Open(data, options);
    }

    private static PdfOpenError Refused(PdfReadException e, PdfOpenOptions options) => new()
    {
        // The handler cannot tell a missing password from a wrong one: no password given, the file asked for one.
        Failure = e.Failure == PdfOpenFailure.WrongPassword && options.Password is null ? PdfOpenFailure.PasswordRequired : e.Failure,
        Reason = e.Message,
    };

    private static PdfOpenError Refused(PdfLimitException e) => new()
    {
        Failure = PdfOpenFailure.LimitExceeded,
        Limit = e.Limit,
        Reason = e.Message,
    };
}
