namespace Pragmatic.Pdf;

/// <summary>Why a form field could not take what an operation gave it.</summary>
public enum PdfFieldFailure
{
    /// <summary>The form has no field of that name.</summary>
    NotFound,

    /// <summary>The field holds no value: a push button, a signature field, or one of a kind this library does not know.</summary>
    TakesNoValue,

    /// <summary>
    ///     The value is not one the field offers: a choice not in a list box or a combo box that takes no typed text, or a state a
    ///     check box or radio group does not have.
    /// </summary>
    ValueNotAllowed,

    /// <summary>A field of that name is already in the form.</summary>
    AlreadyExists,
}
