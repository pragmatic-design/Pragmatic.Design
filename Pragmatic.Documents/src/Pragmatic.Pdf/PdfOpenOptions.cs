using System.Security.Cryptography.X509Certificates;

namespace Pragmatic.Pdf;

/// <summary>How <see cref="PdfDocument.Open(ReadOnlyMemory{byte}, PdfOpenOptions?)" /> reads a file.</summary>
public sealed record PdfOpenOptions
{
    /// <summary>
    ///     The user or the owner password of an encrypted file; null for none. A file encrypted with an empty user password,
    ///     as many are to carry permissions only, opens without one.
    /// </summary>
    public string? Password { get; init; }

    /// <summary>
    ///     The certificate, with its private key, of a recipient of a file encrypted for certificates (the public-key security
    ///     handler); null for none. A file encrypted with passwords ignores it.
    /// </summary>
    public X509Certificate2? Certificate { get; init; }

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
