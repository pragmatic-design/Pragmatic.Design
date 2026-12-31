using System.Security.Cryptography.X509Certificates;

namespace Pragmatic.Pdf.Signing;

/// <summary>
///     A file written with room for its signature and the byte range set: what is left is the CMS, hex-encoded at
///     <see cref="ContentsAt" />. Never changed in place, so it can take another answer after a wrong one.
/// </summary>
/// <param name="Bytes">The whole file, the signature's room filled with zeros.</param>
/// <param name="ContentsAt">Where the hex string opens: the '&lt;' the byte range skips from.</param>
/// <param name="Room">The bytes of CMS the hex string holds.</param>
/// <param name="DocumentDigest">The SHA-256 of the bytes the byte range covers.</param>
/// <param name="SignedAttributes">The DER of the signed attributes over that digest.</param>
/// <param name="HashToSign">The SHA-256 of the signed attributes: what the key signs.</param>
/// <param name="Certificate">The signer's certificate, its public key what the value is checked with.</param>
/// <param name="Options">The options the file was written with.</param>
internal sealed record PreparedFile(
    byte[] Bytes,
    int ContentsAt,
    int Room,
    byte[] DocumentDigest,
    byte[] SignedAttributes,
    byte[] HashToSign,
    X509Certificate2 Certificate,
    PdfSignatureOptions Options)
{
    /// <summary>Where the bytes the byte range covers resume, after the hex string's '&gt;'.</summary>
    public int ContentsEnd => ContentsAt + 2 + Room * 2;
}
