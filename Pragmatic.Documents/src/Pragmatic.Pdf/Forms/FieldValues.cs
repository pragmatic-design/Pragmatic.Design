namespace Pragmatic.Pdf.Forms;

/// <summary>
///     Whether a field can take a value, before anything is written: a choice among its options, a state among its buttons, no
///     more characters than it takes, a number or date its format can read, within its range.
/// </summary>
internal static class FieldValues
{
    /// <summary>Why the field cannot take the value; null when it can.</summary>
    public static PdfFieldError? Check(FormTree tree, FormFieldNode node, string? value)
    {
        var field = node.Field;
        switch (field.Type)
        {
            case PdfFieldType.Text:
                return CheckText(field, value);
            case PdfFieldType.ComboBox when (node.Flags & FieldFlags.Edit) != 0:
                return null; // an editable combo box takes typed text
            case PdfFieldType.ComboBox or PdfFieldType.ListBox:
                return string.IsNullOrEmpty(value) || field.Options.Contains(value)
                    ? null
                    : Refused(field.Name, $"'{value}' is not one of the choices of '{field.Name}': {string.Join(", ", field.Options)}.");
            case PdfFieldType.CheckBox or PdfFieldType.RadioButton:
                return OnState(tree, node, value) is not null || IsOff(value)
                    ? null
                    : Refused(field.Name, $"'{value}' is not a state of '{field.Name}': Off or {string.Join(", ", field.Options)}.");
            default:
                return new PdfFieldError { Field = field.Name, Failure = PdfFieldFailure.TakesNoValue, Reason = $"'{field.Name}' is a {field.Type} field, which holds no value." };
        }
    }

    /// <summary>
    ///     The on-state a value turns on: the state it names, the state of the first button exporting it, or for a yes the
    ///     field's only on-state; null for off or a value the field does not offer. A state or export value the field has wins
    ///     over the words for off and on: Acrobat names the first button of a group <c>0</c>.
    /// </summary>
    public static string? OnState(FormTree tree, FormFieldNode node, string? value)
    {
        if (string.IsNullOrEmpty(value))
            return null;
        var buttons = tree.Buttons(node);
        string? only = null;
        var states = 0;
        foreach (var (_, state, _) in buttons)
        {
            if (state == value)
                return state;
            if (state is not null && state != only)
            {
                only = state;
                states++;
            }
        }

        foreach (var (_, state, export) in buttons)
        {
            if (state is not null && export == value)
                return state;
        }

        return !IsOff(value) && IsYes(value) && states == 1 ? only : null;
    }

    public static bool IsOff(string? value)
        => string.IsNullOrEmpty(value) || value == "0" || value.Equals("off", StringComparison.OrdinalIgnoreCase)
           || value.Equals("no", StringComparison.OrdinalIgnoreCase) || value.Equals("false", StringComparison.OrdinalIgnoreCase);

    private static bool IsYes(string value)
        => value == "1" || value.Equals("yes", StringComparison.OrdinalIgnoreCase) || value.Equals("true", StringComparison.OrdinalIgnoreCase) || value.Equals("on", StringComparison.OrdinalIgnoreCase);

    private static PdfFieldError? CheckText(PdfFormField field, string? value)
    {
        if (string.IsNullOrEmpty(value))
            return null;
        var length = new System.Globalization.StringInfo(value).LengthInTextElements;
        if (field.MaxLength > 0 && length > field.MaxLength)
            return Refused(field.Name, $"'{field.Name}' takes at most {field.MaxLength} characters, not {length}.");
        if (field.Format is { } format && !FieldFormatter.TryShow(format, value, out _, out _))
        {
            return Refused(field.Name, format.Kind == PdfFieldFormatKind.Date
                ? $"'{value}' is not a date '{field.Name}' can read: an ISO 8601 date, or one in the pattern {format.DatePattern}."
                : $"'{value}' is not a number '{field.Name}' can read.");
        }

        if (field.Minimum is null && field.Maximum is null)
            return null;
        if (!FieldFormatter.TryNumber(field.Format, value, out var number))
            return Refused(field.Name, $"'{value}' is not a number, and '{field.Name}' takes a number in a range.");
        if (number < field.Minimum || number > field.Maximum)
            return Refused(field.Name, $"{value} is outside the range of '{field.Name}': {field.Minimum?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "any"} to {field.Maximum?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "any"}.");
        return null;
    }

    private static PdfFieldError Refused(string name, string reason) => new() { Field = name, Failure = PdfFieldFailure.ValueNotAllowed, Reason = reason };
}
