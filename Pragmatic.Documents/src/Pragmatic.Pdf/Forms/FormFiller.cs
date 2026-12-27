using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Forms;

/// <summary>
///     Sets field values and draws them again. Every value is checked against its field before anything is written, and the
///     rewritten fields and widgets replace the originals only once all are built: a fill that fails leaves the form as it was.
/// </summary>
internal static class FormFiller
{
    public static PdfFieldError? Fill(PdfEditSession session, IReadOnlyDictionary<string, string?> values, string? fontFamily)
    {
        var tree = FormTree.Read(session);
        var plan = new List<(FormFieldNode Node, string? Value)>(values.Count);
        foreach (var (name, value) in values)
        {
            ArgumentNullException.ThrowIfNull(name, nameof(values));
            if (tree.Find(name) is not { } node)
                return Refused(name, PdfFieldFailure.NotFound, $"The form has no field named '{name}'.");
            if (Check(tree, node, value) is { } refused)
                return refused;
            plan.Add((node, value));
        }

        if (plan.Count == 0)
            return null;

        var copies = new Dictionary<int, (PdfReference Reference, PdfDictionary Dictionary)>();
        var appearances = new FieldAppearances(session, fontFamily);
        foreach (var (node, value) in plan)
        {
            // The tree read every field as a dictionary.
            var field = Copy(session, copies, node.Reference)!;
            if (node.Field.Type is PdfFieldType.CheckBox or PdfFieldType.RadioButton)
            {
                var on = OnState(tree, node, value);
                field.Set("V", on ?? "Off");
                foreach (var widget in node.Widgets)
                    Copy(session, copies, widget)?.Set("AS", on is not null && tree.StatesOf(widget).Contains(on) ? on : "Off");

                continue;
            }

            var text = value ?? "";
            if (text.Length == 0)
                field.Remove("V");
            else
                field.SetText("V", text);
            var da = DefaultAppearance.Parse(tree.InheritedString(node.Reference, "DA"));
            var quadding = tree.InheritedInteger(node.Reference, "Q", 0);
            foreach (var widget in node.Widgets)
            {
                var copy = Copy(session, copies, widget);
                if (copy is null || session.Get<PdfArray>(copy, "Rect") is not { Count: 4 } rect)
                    continue;
                var bounds = tree.Bounds(rect);
                var appearance = node.Field.Type == PdfFieldType.ListBox
                    ? appearances.List(copy, bounds, node.Field.Options, value, da)
                    : appearances.Text(copy, bounds, text, da, quadding, node.Field.Multiline);
                copy.Set("AP", new PdfDictionary().Set("N", appearance));
            }
        }

        appearances.Finish();
        foreach (var (reference, dictionary) in copies.Values)
            session.Update.Set(reference, dictionary);
        return null;
    }

    /// <summary>Why the field cannot take the value; null when it can.</summary>
    private static PdfFieldError? Check(FormTree tree, FormFieldNode node, string? value)
    {
        var field = node.Field;
        switch (field.Type)
        {
            case PdfFieldType.Text:
                return null;
            case PdfFieldType.ComboBox when (node.Flags & FieldFlags.Edit) != 0:
                return null; // an editable combo box takes typed text
            case PdfFieldType.ComboBox or PdfFieldType.ListBox:
                return string.IsNullOrEmpty(value) || field.Options.Contains(value)
                    ? null
                    : Refused(field.Name, PdfFieldFailure.ValueNotAllowed, $"'{value}' is not one of the choices of '{field.Name}': {string.Join(", ", field.Options)}.");
            case PdfFieldType.CheckBox or PdfFieldType.RadioButton:
                return IsOff(value) || OnState(tree, node, value) is not null
                    ? null
                    : Refused(field.Name, PdfFieldFailure.ValueNotAllowed, $"'{value}' is not a state of '{field.Name}': Off or {string.Join(", ", field.Options)}.");
            default:
                return Refused(field.Name, PdfFieldFailure.TakesNoValue, $"'{field.Name}' is a {field.Type} field, which holds no value.");
        }
    }

    /// <summary>The on-state a value turns on: the state it names, or for a yes the field's only on-state; null for off.</summary>
    private static string? OnState(FormTree tree, FormFieldNode node, string? value)
    {
        if (IsOff(value))
            return null;
        var states = node.Field.Options;
        if (states.Contains(value!))
            return value;
        return IsYes(value!) && states.Count == 1 ? states[0] : null;
    }

    private static bool IsOff(string? value)
        => string.IsNullOrEmpty(value) || value is "Off" or "0" || value.Equals("no", StringComparison.OrdinalIgnoreCase) || value.Equals("false", StringComparison.OrdinalIgnoreCase) || value.Equals("off", StringComparison.OrdinalIgnoreCase);

    private static bool IsYes(string value)
        => value == "1" || value.Equals("yes", StringComparison.OrdinalIgnoreCase) || value.Equals("true", StringComparison.OrdinalIgnoreCase) || value.Equals("on", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    ///     The copy an object is rewritten as, made on its first change, so a field merged with its widget is one copy; null for
    ///     an object that is not a dictionary, which is left alone.
    /// </summary>
    private static PdfDictionary? Copy(PdfEditSession session, Dictionary<int, (PdfReference, PdfDictionary)> copies, PdfReference reference)
    {
        if (copies.TryGetValue(reference.Number, out var existing))
            return existing.Item2;
        if (session.Lookup(reference) is not PdfDictionary original)
            return null;
        var copy = FormObjects.Copy(original);
        copies[reference.Number] = (reference, copy);
        return copy;
    }

    private static PdfFieldError Refused(string name, PdfFieldFailure failure, string reason) => new() { Field = name, Failure = failure, Reason = reason };
}
