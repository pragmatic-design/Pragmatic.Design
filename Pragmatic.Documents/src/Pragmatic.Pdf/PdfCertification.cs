namespace Pragmatic.Pdf;

/// <summary>
///     What a certified document lets change after its certification signature (ISO 32000-1 §12.8.2.2, the DocMDP permission
///     levels). A change outside them leaves the signature intact over its revision and is reported as forbidden.
/// </summary>
public enum PdfCertification
{
    /// <summary>No change at all: not a form fill, not another signature.</summary>
    NoChanges = 1,

    /// <summary>Filling in the form and signing it.</summary>
    FormFilling = 2,

    /// <summary>Filling in the form, signing it, and adding, changing or removing annotations.</summary>
    FormFillingAndAnnotations = 3,
}
