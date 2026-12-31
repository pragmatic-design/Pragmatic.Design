namespace Pragmatic.Pdf;

/// <summary>The cipher a file is encrypted with, and the revision of the security handler that names it.</summary>
public enum PdfEncryptionAlgorithm
{
    /// <summary>AES with a 256-bit key: revision 6 of ISO 32000-2, or version 5 of the public-key handler. The default.</summary>
    Aes256,

    /// <summary>
    ///     AES with a 128-bit key by crypt filters: revision 4 of ISO 32000-1, or version 4 of the public-key handler. For
    ///     readers older than PDF 1.7 extension level 3. Its key derivation is MD5 or SHA-1 based, weaker than AES-256's.
    /// </summary>
    Aes128,

    /// <summary>
    ///     RC4 with a 128-bit key: revision 3 of ISO 32000-1, for readers older than PDF 1.5. RC4 is broken: use it only when a
    ///     reader can open nothing else. It has no crypt filters, so metadata left in the clear and embedded-file-only encryption
    ///     are refused with it, and it is not offered for certificates.
    /// </summary>
    Rc4,
}
