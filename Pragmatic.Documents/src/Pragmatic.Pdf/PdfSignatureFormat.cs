namespace Pragmatic.Pdf;

/// <summary>The kind of CMS signature written into a document.</summary>
public enum PdfSignatureFormat
{
    /// <summary>
    ///     PAdES (ETSI EN 319 142), <c>ETSI.CAdES.detached</c>: the signing certificate bound into the signed attributes, the
    ///     time only in the signature dictionary. Baseline B, or T with a time-stamp. What the EU's eIDAS asks for.
    /// </summary>
    Pades,

    /// <summary>
    ///     <c>adbe.pkcs7.detached</c>: the signing time among the signed attributes, the certificate not bound. For a
    ///     validator that predates PAdES.
    /// </summary>
    Pkcs7,
}
