using Pragmatic.Pdf.Forms;
using Pragmatic.Result;

namespace Pragmatic.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>The fields of the document's interactive form with their values, in the order of the field tree; the edits made counted.</summary>
    /// <returns>The fields, none when the document has no form, or the part of the file that could not be read.</returns>
    public Result<IReadOnlyList<PdfFormField>, PdfReadError> ReadFields()
        => Guarded<IReadOnlyList<PdfFormField>>(() => FormTree.Read(Session()).Fields);

    /// <summary>
    ///     Sets fields' values by full name and draws them again: the text in an embedded font, sized as the field asks, a check
    ///     box or radio group switched to the state named. Every widget of a field shows the new value; the other fields stay.
    /// </summary>
    /// <param name="values">
    ///     The values by full name. Text and choice fields take the text; a check box takes its on-state, or <c>Yes</c>,
    ///     <c>true</c>, <c>On</c> or <c>1</c> to check it and <c>Off</c>, <c>No</c>, <c>false</c>, <c>0</c> or null to clear it;
    ///     a radio group takes the state of the button to turn on.
    /// </param>
    /// <param name="fontFamily">
    ///     The font family of the text drawn, looked up among the machine's fonts; null, or a family the machine lacks, for the
    ///     packaged Noto Sans, which draws the same everywhere.
    /// </param>
    /// <returns>
    ///     Nothing; or the first field that cannot take its value; or the part of the file that could not be read. On a failure
    ///     no field is changed.
    /// </returns>
    public VoidResult<PdfFieldError, PdfReadError> FillFields(IReadOnlyDictionary<string, string?> values, string? fontFamily = null)
    {
        ArgumentNullException.ThrowIfNull(values);
        return Guarded2(() => FormFiller.Fill(Session(), values, fontFamily));
    }

    /// <summary>
    ///     Adds fields with their widgets to the pages named, creating the form when the document has none. Each gets an
    ///     appearance showing its first value; a signature field is left empty for a signer.
    /// </summary>
    /// <param name="fields">The fields to add.</param>
    /// <param name="fontFamily">The font family of the text drawn, as for <see cref="FillFields" />.</param>
    /// <returns>Nothing; or a name the form already holds; or the part of the file that could not be read. On a failure no field is added.</returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="fields" /> is empty, names one field twice, adds a radio group, gives a choice field no options, or
    ///     gives a field a first value its options lack.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">A field names a page the document lacks, or has a box with no area or a negative font size.</exception>
    public VoidResult<PdfFieldError, PdfReadError> AddFields(IReadOnlyList<PdfFieldDefinition> fields, string? fontFamily = null)
    {
        ArgumentNullException.ThrowIfNull(fields);
        FieldAdder.Check(fields, PageCount);
        return Guarded2(() => FieldAdder.Add(Session(), fields, fontFamily));
    }

    /// <summary>
    ///     Paints every visible widget's appearance into its page and removes the form: what is left is page content, which no
    ///     viewer lets a person change. A widget a viewer hides is dropped.
    /// </summary>
    /// <returns>Nothing, or the part of the file that could not be read; the document is then as it was.</returns>
    public VoidResult<PdfReadError> FlattenFields() => Guarded(() => FormFlattener.Flatten(Session()));

    /// <summary>An operation whose failure may be a field's as well as the file's.</summary>
    private VoidResult<PdfFieldError, PdfReadError> Guarded2(Func<PdfFieldError?> operation)
    {
        // Wrapped, since a Result holds no null value and no field error is the success.
        var result = Guarded(() => ValueTuple.Create(operation()));
        if (result.TryGetError(out var error))
            return error;
        return result.Value.Item1 is { } field ? field : VoidResult<PdfFieldError, PdfReadError>.Success();
    }
}
