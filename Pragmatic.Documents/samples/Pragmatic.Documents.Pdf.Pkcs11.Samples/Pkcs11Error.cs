using Pragmatic.Result;

namespace Pragmatic.Documents.Pdf.Pkcs11.Samples;

/// <summary>Why the token did not give a key to sign with: the module, the token, the PIN or the key.</summary>
public sealed record Pkcs11Error : Error
{
    /// <summary>What went wrong, with the PKCS#11 return value when the token gave one.</summary>
    public required string Reason { get; init; }

    /// <inheritdoc />
    public override string Code => "PKCS11_KEY_UNAVAILABLE";

    /// <inheritdoc />
    public override int StatusCode => 503;

    /// <inheritdoc />
    public override string Title => "The signing key is not available";

    /// <inheritdoc />
    public override string? Description => Reason;
}
