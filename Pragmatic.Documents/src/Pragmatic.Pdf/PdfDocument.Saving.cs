using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Reading;
using Pragmatic.Result;

namespace Pragmatic.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>
    ///     Whether <see cref="SaveIncremental()" /> can write the edits after the original bytes: not for a file that was
    ///     repaired, whose damaged cross-reference data an update cannot follow, nor once pages of another document were inserted,
    ///     which writes the document again.
    /// </summary>
    public bool CanSaveIncrementally => !WasRepaired && !_rewritten;

    /// <summary>
    ///     The original file with the edits appended as one incremental update: every byte before it as it was, so a signature
    ///     over them stays valid, and an encrypted file stays encrypted. With no edits, the original file.
    /// </summary>
    /// <returns>The file, or the part of the original that could not be read.</returns>
    /// <exception cref="InvalidOperationException"><see cref="CanSaveIncrementally" /> is false.</exception>
    public Result<byte[], PdfReadError> SaveIncremental()
    {
        using var output = new MemoryStream(Reader.Data.Length + 4096);
        var saved = SaveIncremental(output);
        return saved.TryGetError(out var error) ? error : output.ToArray();
    }

    /// <summary>Writes what <see cref="SaveIncremental()" /> returns to a stream. The stream is not closed.</summary>
    /// <returns>Nothing, or the part of the original that could not be read; what was written by then is not a file.</returns>
    /// <exception cref="InvalidOperationException"><see cref="CanSaveIncrementally" /> is false.</exception>
    public VoidResult<PdfReadError> SaveIncremental(Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (!CanSaveIncrementally)
        {
            throw new InvalidOperationException(WasRepaired
                ? "The file was repaired: an update cannot follow its damaged cross-reference data. Save it instead."
                : "Pages of another document were inserted, which wrote the document again. Save it instead.");
        }

        return Guarded(() =>
        {
            if (_session is { HasChanges: true })
                _session.WriteTo(output);
            else
                output.Write(Reader.Data.Span);
        });
    }

    /// <summary>
    ///     The document written as a new file: the edits applied, earlier updates collapsed, and only what the document reaches,
    ///     so replaced and removed objects are gone. A signature does not survive, since what it signed were the old bytes.
    /// </summary>
    /// <param name="options">What else the rewrite does; null for the defaults.</param>
    /// <returns>The file, or the part of the original that could not be read.</returns>
    /// <exception cref="InvalidOperationException">
    ///     The document is encrypted and the options give neither <see cref="PdfSaveOptions.Encryption" /> nor
    ///     <see cref="PdfSaveOptions.RemoveEncryption" />.
    /// </exception>
    /// <exception cref="ArgumentException"><see cref="PdfSaveOptions.Encryption" /> has an empty owner password.</exception>
    public Result<byte[], PdfReadError> Save(PdfSaveOptions? options = null)
    {
        using var output = new MemoryStream(Reader.Data.Length);
        var saved = Save(output, options);
        return saved.TryGetError(out var error) ? error : output.ToArray();
    }

    /// <summary>Writes what <see cref="Save(PdfSaveOptions?)" /> returns to a stream. The stream is not closed.</summary>
    /// <returns>Nothing, or the part of the original that could not be read; what was written by then is not a file.</returns>
    /// <exception cref="InvalidOperationException">
    ///     The document is encrypted and the options give neither <see cref="PdfSaveOptions.Encryption" /> nor
    ///     <see cref="PdfSaveOptions.RemoveEncryption" />.
    /// </exception>
    /// <exception cref="ArgumentException"><see cref="PdfSaveOptions.Encryption" /> has an empty owner password.</exception>
    public VoidResult<PdfReadError> Save(Stream output, PdfSaveOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        options ??= new PdfSaveOptions();
        options.Encryption?.Check();
        if (IsEncrypted && options.Encryption is null && !options.RemoveEncryption)
            throw new InvalidOperationException("The document is encrypted: give the rewrite an Encryption to write it under a new key, set RemoveEncryption to write it plain, or save it incrementally to keep its encryption.");
        return Guarded(() => PdfRewriter.WriteTo(output, Current(), options));
    }

    /// <summary>
    ///     A reader of the document as edited: the file itself with no edits, else the file with the edits' update read back.
    ///     The update read back is never handed out, which is what lets one follow a repaired file.
    /// </summary>
    private PdfDocumentReader Current()
    {
        if (_session is not { HasChanges: true })
            return Reader;
        using var buffer = new MemoryStream(Reader.Data.Length + 4096);
        _session.WriteTo(buffer);
        return PdfDocumentReader.Open(buffer.ToArray(), Reader.IsEncrypted ? _options.Password : null, Reader.Budget);
    }

    /// <summary>Makes a file this library wrote of the document the one it edits from now on.</summary>
    private void Rebase(byte[] data)
    {
        var reader = PdfDocumentReader.Open(data, null, new PdfReadBudget(_options.Limits));
        var pages = PdfPageInfoReader.Read(reader);
        Reader = reader;
        _openedPages = pages;
        _session = null;
        _rewritten = true;
    }

    private VoidResult<PdfReadError> Guarded(Action operation)
    {
        var result = Guarded(() =>
        {
            operation();
            return true;
        });
        return result.TryGetError(out var error) ? error : VoidResult<PdfReadError>.Success();
    }

    /// <summary>Runs an operation that reads the file within its limits, a read failure returned as a <see cref="PdfReadError" />.</summary>
    private Result<T, PdfReadError> Guarded<T>(Func<T> operation)
    {
        var budget = Reader.Budget;
        budget.BeginOperation();
        try
        {
            return operation();
        }
        catch (PdfReadException e)
        {
            return new PdfReadError { Reason = e.Message };
        }
        catch (PdfLimitException e)
        {
            return new PdfReadError { Limit = e.Limit, Reason = e.Message };
        }
        finally
        {
            budget.EndOperation();
        }
    }
}
