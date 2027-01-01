using System.Security;
using System.Text;
using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Forms;

/// <summary>
///     Sets field values and draws them again. Every value is checked against its field before anything is written, the
///     calculated ones included, and the rewritten fields and widgets replace the originals only once all are built: a fill
///     that fails leaves the form as it was. Everything else in the dictionaries, the actions among it, is kept.
/// </summary>
internal static class FormFiller
{
    public static PdfFieldError? Fill(PdfEditSession session, IReadOnlyDictionary<string, string?> values, string? fontFamily, PdfFieldCalculator? calculate = null)
    {
        var tree = FormTree.Read(session);
        var plan = new Dictionary<int, (FormFieldNode Node, string? Value)>();
        foreach (var (name, value) in values)
        {
            ArgumentNullException.ThrowIfNull(name, nameof(values));
            if (tree.Find(name) is not { } node)
                return new PdfFieldError { Field = name, Failure = PdfFieldFailure.NotFound, Reason = $"The form has no field named '{name}'." };
            if (FieldValues.Check(tree, node, value) is { } refused)
                return refused;
            plan[node.Reference.Number] = (node, value);
        }

        if (calculate is not null && Calculate(tree, plan, calculate) is { } failed)
            return failed;
        if (plan.Count == 0)
            return null;

        var copies = new Dictionary<int, (PdfReference Reference, PdfDictionary Dictionary)>();
        var appearances = new FieldAppearances(session, fontFamily);
        foreach (var (node, value) in plan.Values)
        {
            // The tree read every field as a dictionary.
            var field = Copy(session, copies, node.Reference)!;
            if (node.Field.Type is PdfFieldType.CheckBox or PdfFieldType.RadioButton)
            {
                var on = FieldValues.OnState(tree, node, value);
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
            if (node.Field.RichText)
            {
                if (text.Length == 0)
                    field.Remove("RV");
                else
                    field.SetText("RV", RichValue(text));
            }

            var da = DefaultAppearance.Parse(tree.InheritedString(node.Reference, "DA"));
            var shown = Shown(node.Field, text, ref da);
            var quadding = tree.InheritedInteger(node.Reference, "Q", 0);
            foreach (var widget in node.Widgets)
            {
                var copy = Copy(session, copies, widget);
                if (copy is null || session.Get<PdfArray>(copy, "Rect") is not { Count: 4 } rect)
                    continue;
                var bounds = tree.Bounds(rect);
                var appearance = node.Field switch
                {
                    { Type: PdfFieldType.ListBox } => appearances.List(copy, bounds, node.Field.Options, value, da),
                    { Comb: true } => appearances.Comb(copy, bounds, shown, da, node.Field.MaxLength),
                    _ => appearances.Text(copy, bounds, shown, da, quadding, node.Field.Multiline),
                };
                copy.Set("AP", new PdfDictionary().Set("N", appearance));
            }
        }

        appearances.Finish();
        foreach (var (reference, dictionary) in copies.Values)
            session.Update.Set(reference, dictionary);
        return null;
    }

    /// <summary>
    ///     The rich value of a plain text (ISO 32000-1 §12.7.3.4): an XHTML body, a paragraph for each line. Rich text that
    ///     styled the old value is replaced, since it no longer matches the value.
    /// </summary>
    internal static string RichValue(string text)
    {
        var body = new StringBuilder("<?xml version=\"1.0\"?><body xmlns=\"http://www.w3.org/1999/xhtml\">");
        foreach (var line in text.ReplaceLineEndings("\n").Split('\n'))
            body.Append("<p>").Append(SecurityElement.Escape(line)).Append("</p>");
        return body.Append("</body>").ToString();
    }

    /// <summary>What the appearance shows: the value as its format shows it, in red when the format asks, or masked for a password.</summary>
    private static string Shown(PdfFormField field, string text, ref DefaultAppearance da)
    {
        if (text.Length == 0)
            return text;
        if (field.Password)
            return new string('*', new System.Globalization.StringInfo(text).LengthInTextElements);
        if (field.Format is { } format && FieldFormatter.TryShow(format, text, out var shown, out var red))
        {
            if (red)
                da = da with { R = 1, G = 0, B = 0 };
            return shown;
        }

        return text;
    }

    /// <summary>
    ///     Runs the calculator on each calculated field in the form's order, with the values the fill and the calculations before
    ///     it left, and adds what it returns to the plan once checked; the first value a field cannot take fails the fill.
    /// </summary>
    private static PdfFieldError? Calculate(FormTree tree, Dictionary<int, (FormFieldNode Node, string? Value)> plan, PdfFieldCalculator calculate)
    {
        var current = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var node in tree.Nodes)
            current[node.Field.Name] = plan.TryGetValue(node.Reference.Number, out var planned) ? ValueAfter(tree, node, planned.Value) : node.Field.Value;

        foreach (var node in tree.Nodes.Where(static n => n.Field.CalculationOrder is not null).OrderBy(static n => n.Field.CalculationOrder))
        {
            var value = calculate(node.Field with { Value = current[node.Field.Name] }, current);
            if (FieldValues.Check(tree, node, value) is { } refused)
                return refused;
            plan[node.Reference.Number] = (node, value);
            current[node.Field.Name] = ValueAfter(tree, node, value);
        }

        return null;
    }

    /// <summary>The value a field reads as once set to <paramref name="value" />: a button's export value, a text as given.</summary>
    private static string? ValueAfter(FormTree tree, FormFieldNode node, string? value)
    {
        if (node.Field.Type is not (PdfFieldType.CheckBox or PdfFieldType.RadioButton))
            return string.IsNullOrEmpty(value) ? null : value;
        var on = FieldValues.OnState(tree, node, value);
        return on is null ? null : tree.Buttons(node).Find(b => b.State == on).Export;
    }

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
}
