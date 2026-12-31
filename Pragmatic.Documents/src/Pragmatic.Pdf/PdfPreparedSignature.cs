using System.Security.Cryptography.X509Certificates;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Signing;

namespace Pragmatic.Pdf;

/// <summary>
///     A signature made ready by <see cref="PdfDocument.PrepareSignature" />: the file is written with its field and room, and
///     waits for the value. Send <see cref="HashToSign" /> to a key that signs a hash and give its answer to
///     <see cref="PdfDocument.EmbedSignature" />; or send <see cref="DocumentDigest" /> to a service that returns a whole CMS
///     and give that to <see cref="PdfDocument.EmbedCms" />. It holds no key and nothing secret, and it stays good after a
///     wrong answer is refused, until the document changes.
/// </summary>
public sealed class PdfPreparedSignature
{
    internal PdfPreparedSignature(PreparedFile file, PdfDocumentReader source)
    {
        File = file;
        Source = source;
    }

    /// <summary>
    ///     The SHA-256 of the signed attributes, which carry the document's digest: the 32 bytes a key signs, RSA PKCS#1 v1.5 or
    ///     ECDSA.
    /// </summary>
    public byte[] HashToSign => File.HashToSign.ToArray();

    /// <summary>The SHA-256 of the bytes the signature covers: what a service that builds the CMS itself signs.</summary>
    public byte[] DocumentDigest => File.DocumentDigest.ToArray();

    /// <summary>The bytes kept for the CMS; one larger is refused with <see cref="PdfSignatureFailure.SignatureTooLarge" />.</summary>
    public int Room => File.Room;

    /// <summary>The signer's certificate the signature was prepared for.</summary>
    public X509Certificate2 Certificate => File.Certificate;

    /// <summary>The signature field the signature goes into.</summary>
    public string FieldName => File.Options.FieldName;

    internal PreparedFile File { get; }

    /// <summary>The reader of the document as it was prepared: the document has not changed since while it is still its reader.</summary>
    internal PdfDocumentReader Source { get; }
}
