namespace Pragmatic.Pdf;

/// <summary>Common kinds of personal data <see cref="PdfRedactionSearch" /> finds without a pattern of the caller's.</summary>
public enum PdfRedactionPattern
{
    /// <summary>An e-mail address: a local part, <c>@</c>, and a domain with a top-level part of two letters or more.</summary>
    Email,

    /// <summary>
    ///     An IBAN (ISO 13616): two letters, two check digits and up to thirty letters and digits, in groups of four or not;
    ///     found only when its check digits are right.
    /// </summary>
    Iban,

    /// <summary>
    ///     An Italian fiscal code (<i>codice fiscale</i>) of a person: sixteen letters and digits, the digits possibly replaced
    ///     by letters (<i>omocodia</i>); found only when its check letter is right.
    /// </summary>
    ItalianFiscalCode,
}
