namespace Pragmatic.Pdf.Security;

/// <summary>How a crypt filter encrypts a string or a stream (ISO 32000-1 §7.6.5, table 25).</summary>
internal enum CryptMethod
{
    /// <summary>Not encrypted: the Identity filter, or <c>/CFM /None</c>.</summary>
    None,

    /// <summary>RC4 under a key per object (<c>/V2</c>, and every revision before crypt filters).</summary>
    Rc4,

    /// <summary>AES-128 under a key per object (<c>/AESV2</c>).</summary>
    AesV2,

    /// <summary>AES-256 under the file key itself (<c>/AESV3</c>).</summary>
    AesV3,
}
