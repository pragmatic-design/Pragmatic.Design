using Pragmatic.Pdf.Security;

namespace Pragmatic.Pdf;

/// <summary>
///     How a file is encrypted with passwords when it is written: every string and stream under a random key that either
///     password opens, with AES-256 (ISO 32000-2, revision 6) unless <see cref="Algorithm" /> says otherwise. Passwords are
///     prepared with SASLprep (RFC 4013) for AES-256, as ISO 32000-2 asks; the older revisions take Latin-1 characters only.
/// </summary>
public sealed record PdfEncryption
{
    /// <summary>The password that opens the file with every permission. It must not be empty, or anyone would be the owner.</summary>
    public required string OwnerPassword { get; init; }

    /// <summary>
    ///     The password that opens the file with <see cref="Permissions" />. Empty, the default, lets anyone open it, and the
    ///     permissions still apply.
    /// </summary>
    public string UserPassword { get; init; } = "";

    /// <summary>What the user password allows. Default: <see cref="PdfPermissions.All" />.</summary>
    public PdfPermissions Permissions { get; init; } = PdfPermissions.All;

    /// <summary>The cipher. Default: <see cref="PdfEncryptionAlgorithm.Aes256" />.</summary>
    public PdfEncryptionAlgorithm Algorithm { get; init; } = PdfEncryptionAlgorithm.Aes256;

    /// <summary>
    ///     Whether the XMP metadata stream is encrypted with the rest. False writes <c>/EncryptMetadata false</c> and leaves it
    ///     readable without a password, for search engines and archives. Not with <see cref="PdfEncryptionAlgorithm.Rc4" />.
    /// </summary>
    public bool EncryptMetadata { get; init; } = true;

    /// <summary>
    ///     Encrypt only the embedded files (<c>/EFF</c>): the document itself stays readable without a password, and its
    ///     attachments open with one. Not with <see cref="PdfEncryptionAlgorithm.Rc4" />.
    /// </summary>
    public bool EmbeddedFilesOnly { get; init; }

    /// <summary>The /P value: the permission bits, with the bits the standard reserves set as it requires.</summary>
    internal int PValue => unchecked((int)0xFFFFF0C0) | (int)(Permissions & PdfPermissions.All);

    /// <summary>Refuses an encryption a caller got wrong.</summary>
    internal void Check()
    {
        ArgumentNullException.ThrowIfNull(OwnerPassword);
        ArgumentNullException.ThrowIfNull(UserPassword);
        if (OwnerPassword.Length == 0)
            throw new ArgumentException("The owner password must not be empty: anyone could open the file as its owner.", nameof(OwnerPassword));
        if (Algorithm == PdfEncryptionAlgorithm.Rc4 && (!EncryptMetadata || EmbeddedFilesOnly))
            throw new ArgumentException("RC4 (revision 3) has no crypt filters: metadata in the clear and embedded-file-only encryption need AES.", nameof(Algorithm));
        if (Algorithm == PdfEncryptionAlgorithm.Aes256)
        {
            if (SaslPrep.TryPrepare(OwnerPassword) is null)
                throw new ArgumentException("The owner password has a character SASLprep (RFC 4013) prohibits: a control character, a private-use or non-character code point, or a mix of directions.", nameof(OwnerPassword));
            if (SaslPrep.TryPrepare(UserPassword) is null)
                throw new ArgumentException("The user password has a character SASLprep (RFC 4013) prohibits: a control character, a private-use or non-character code point, or a mix of directions.", nameof(UserPassword));
        }
        else if (OwnerPassword.Any(c => c > 'ÿ') || UserPassword.Any(c => c > 'ÿ'))
        {
            // Revisions 3 and 4 take the password as bytes, one per character: anything past Latin-1 would be lost.
            throw new ArgumentException("AES-128 and RC4 take passwords of Latin-1 characters only; use AES-256 for any other.", nameof(Algorithm));
        }
    }
}
