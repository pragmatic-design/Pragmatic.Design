using System.Security.Cryptography.X509Certificates;

namespace Pragmatic.Pdf;

/// <summary>A person a file is encrypted for: their certificate, and what the file lets them do once they open it.</summary>
public sealed record PdfEncryptionRecipient
{
    /// <summary>The recipient's certificate, with an RSA public key. Its private key is not needed, nor read.</summary>
    public required X509Certificate2 Certificate { get; init; }

    /// <summary>What this recipient may do. Default: <see cref="PdfPermissions.All" />.</summary>
    public PdfPermissions Permissions { get; init; } = PdfPermissions.All;
}
