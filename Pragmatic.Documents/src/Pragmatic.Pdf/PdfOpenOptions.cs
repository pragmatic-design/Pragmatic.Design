namespace Pragmatic.Pdf;

/// <summary>How <see cref="PdfDocument.Open(ReadOnlyMemory{byte}, PdfOpenOptions?)" /> reads a file.</summary>
public sealed record PdfOpenOptions
{
    /// <summary>
    ///     The user or the owner password of an encrypted file; null for none. A file encrypted with an empty user password,
    ///     as many are to carry permissions only, opens without one.
    /// </summary>
    public string? Password { get; init; }

    /// <summary>The bounds the file is read within.</summary>
    public PdfReadLimits Limits
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            field = value;
        }
    } = PdfReadLimits.Default;
}
