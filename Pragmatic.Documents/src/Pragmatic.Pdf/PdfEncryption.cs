namespace Pragmatic.Pdf;

/// <summary>
///     How a file is encrypted when it is written: AES-256 (ISO 32000-2, revision 6), every string and stream under a random
///     key that either password opens.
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

    /// <summary>The /P value: the permission bits, with the bits the standard reserves set as it requires.</summary>
    internal int PValue => unchecked((int)0xFFFFF0C0) | (int)(Permissions & PdfPermissions.All);

    /// <summary>Refuses an encryption a caller got wrong.</summary>
    internal void Check()
    {
        ArgumentNullException.ThrowIfNull(OwnerPassword);
        ArgumentNullException.ThrowIfNull(UserPassword);
        if (OwnerPassword.Length == 0)
            throw new ArgumentException("The owner password must not be empty: anyone could open the file as its owner.", nameof(OwnerPassword));
    }
}
