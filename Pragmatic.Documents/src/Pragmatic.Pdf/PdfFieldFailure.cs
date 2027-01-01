namespace Pragmatic.Pdf;

/// <summary>Why a form field could not take what an operation gave it.</summary>
public enum PdfFieldFailure
{
    /// <summary>The form has no field of that name.</summary>
    NotFound,

    /// <summary>The field holds no value: a push button, a signature field, or one of a kind this library does not know.</summary>
    TakesNoValue,

    /// <summary>
    ///     The value is not one the field offers: a choice not in a list box or a combo box that takes no typed text, a state a
    ///     check box or radio group does not have, more characters than the field takes, a value a formatted field cannot read
    ///     as its number or date, or one outside its range.
    /// </summary>
    ValueNotAllowed,

    /// <summary>A field of that name is already in the form.</summary>
    AlreadyExists,

    /// <summary>The form data to import is not an FDF or XFDF file this library can read.</summary>
    MalformedData,
}
