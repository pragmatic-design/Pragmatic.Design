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
    ///     A formatted field keeps the value given and shows it formatted; a comb field draws a character in each cell; a password
    ///     field shows an asterisk for each character; a rich-text field gets its rich value again from the plain text.
    /// </summary>
    /// <remarks>
    ///     The value of a password field is written in the file, as the caller asked: a viewer that lets a person type one does
    ///     not store it, and this library does not hide what it is given. Actions are kept as they were and none is run.
    /// </remarks>
    /// <param name="values">
    ///     The values by full name. Text and choice fields take the text; a check box takes its on-state, or <c>Yes</c>,
    ///     <c>true</c>, <c>On</c> or <c>1</c> to check it and <c>Off</c>, <c>No</c>, <c>false</c>, <c>0</c> or null to clear it;
    ///     a radio group takes the state or the export value of the button to turn on. A number or percentage field takes the
    ///     number (<c>1234.5</c>, a comma for the decimals when its format writes one); a date field takes an ISO 8601 date
    ///     (<c>2026-03-05</c>, a time allowed) or a date in its own pattern.
    /// </param>
    /// <param name="fontFamily">
    ///     The font family of the text drawn, looked up among the machine's fonts; null, or a family the machine lacks, for the
    ///     packaged Noto Sans, which draws the same everywhere.
    /// </param>
    /// <param name="calculate">
    ///     Computes the calculated fields again, in the form's calculation order, after the values given are set; null leaves
    ///     them as they are. What it returns is checked and drawn as a value given would be.
    /// </param>
    /// <returns>
    ///     Nothing; or the first field that cannot take its value; or the part of the file that could not be read. On a failure
    ///     no field is changed.
    /// </returns>
    public VoidResult<PdfFieldError, PdfReadError> FillFields(IReadOnlyDictionary<string, string?> values, string? fontFamily = null, PdfFieldCalculator? calculate = null)
    {
        ArgumentNullException.ThrowIfNull(values);
        return Guarded2(() => FormFiller.Fill(Session(), values, fontFamily, calculate));
    }

    /// <summary>
    ///     The values of the form's fields, in an FDF or XFDF file: every field that holds a value, the empty ones included, by
    ///     its place in the field tree. A check box or radio group gives the state of its button that is on.
    /// </summary>
    /// <remarks>Only values are written: the annotations an FDF file can also carry are not exported.</remarks>
    /// <param name="format">FDF or XFDF.</param>
    /// <returns>The file, or the part of the document that could not be read.</returns>
    public Result<byte[], PdfReadError> ExportFieldValues(PdfFieldDataFormat format)
        => Guarded(() => FieldData.Export(Session(), format));

    /// <summary>
    ///     Fills the fields an FDF or XFDF file gives values for, as <see cref="FillFields" /> does: the format is told from the
    ///     data, a field the file names with no value is cleared.
    /// </summary>
    /// <remarks>The annotations an FDF file can carry, and its scripts, are not imported.</remarks>
    /// <param name="data">The FDF or XFDF file.</param>
    /// <param name="fontFamily">The font family of the text drawn, as for <see cref="FillFields" />.</param>
    /// <returns>
    ///     Nothing; or the data that is not an FDF or XFDF file, or the first field the document lacks or that cannot take its
    ///     value; or the part of the document that could not be read. On a failure no field is changed.
    /// </returns>
    public VoidResult<PdfFieldError, PdfReadError> ImportFieldValues(byte[] data, string? fontFamily = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        return Guarded2(() => FieldData.Import(Session(), data, fontFamily));
    }

    /// <summary>The XFA form the document carries besides its AcroForm, the edits made counted.</summary>
    /// <returns>The XFA form, one with no packets when the document has none; or the part of the file that could not be read.</returns>
    public Result<PdfXfaForm, PdfReadError> ReadXfa() => Guarded(() => XfaForms.Read(Session()));

    /// <summary>
    ///     Removes the XFA form and keeps the AcroForm, so every reader shows the same fields and values: the form's
    ///     <c>/XFA</c> entry and the catalog's <c>/NeedsRendering</c> go. A document with no XFA form is left as it was.
    /// </summary>
    /// <remarks>A dynamic XFA form has no AcroForm fields to keep: removing it leaves the pages the file holds and no form.</remarks>
    /// <returns>Nothing, or the part of the file that could not be read; the document is then as it was.</returns>
    public VoidResult<PdfReadError> RemoveXfa() => Guarded(() => XfaForms.Remove(Session()));

    /// <summary>
    ///     Adds fields with their widgets to the pages named, creating the form when the document has none. Each gets an
    ///     appearance showing its first value; a signature field is left empty for a signer.
    /// </summary>
    /// <param name="fields">The fields to add.</param>
    /// <param name="fontFamily">The font family of the text drawn, as for <see cref="FillFields" />.</param>
    /// <returns>Nothing; or a name the form already holds; or the part of the file that could not be read. On a failure no field is added.</returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="fields" /> is empty, names one field twice, gives a choice field no options, gives a field a first value
    ///     its options lack or longer than its maximum length, gives a radio group fewer than two export values, export values
    ///     that repeat, a box count other than theirs or a box in <see cref="PdfFieldDefinition.Bounds" />, gives buttons to
    ///     another kind, asks for a comb with no maximum length or on several lines or a password, a multi-line password, or a
    ///     maximum length, comb, password or rich text on a field that is not a text field.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     A field names a page the document lacks, or has a box with no area, a negative font size or a negative maximum length.
    /// </exception>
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
