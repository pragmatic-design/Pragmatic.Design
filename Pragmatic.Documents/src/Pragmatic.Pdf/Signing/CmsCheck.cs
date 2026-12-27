using System.Security.Cryptography.X509Certificates;

namespace Pragmatic.Pdf.Signing;

/// <summary>What checking one CMS signature gave: whether the signed bytes are the ones covered, whether it verifies, who signed.</summary>
internal sealed record CmsCheck(bool DigestMatches, bool SignatureValid, X509Certificate2? Signer, DateTimeOffset? SigningTime, string? Problem)
{
    /// <summary>The signature's time-stamp token, when it carries one.</summary>
    public PdfSignatureTimestamp? Timestamp { get; init; }

    public static CmsCheck Failed(string problem) => new(false, false, null, null, problem);
}
