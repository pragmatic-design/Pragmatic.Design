using System.Globalization;
using System.Text;
using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Forms;

/// <summary>
///     Adds fields to an edit, each one dictionary that is both the field and its widget. The text a viewer types in is set in
///     Helvetica, named <c>/Helv</c> in the form's resources as viewers expect; the appearances drawn here use an embedded font,
///     so the value shows the same everywhere. Nothing of the document changes until every field is built.
/// </summary>
internal static class FieldAdder
{
    private const string TypingFont = "Helv";

    /// <summary>The mistakes a caller can make in the definitions, refused before the file is read.</summary>
    public static void Check(IReadOnlyList<PdfFieldDefinition> fields, int pageCount)
    {
        if (fields.Count == 0)
            throw new ArgumentException("At least one field is required.", nameof(fields));
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in fields)
        {
            ArgumentNullException.ThrowIfNull(field, nameof(fields));
            if (string.IsNullOrEmpty(field.Name))
                throw new ArgumentException("A field needs a name.", nameof(fields));
            if (!names.Add(field.Name))
                throw new ArgumentException($"The field '{field.Name}' is named twice.", nameof(fields));
            if (field.Page < 1 || field.Page > pageCount)
                throw new ArgumentOutOfRangeException(nameof(fields), field.Page, $"The document has {pageCount} pages.");
            ArgumentNullException.ThrowIfNull(field.Options, nameof(fields));
            ArgumentNullException.ThrowIfNull(field.Buttons, nameof(fields));
            if (field.Type == PdfFieldType.RadioButton)
                CheckRadio(field);
            else if (field.Buttons.Count > 0)
                throw new ArgumentException($"'{field.Name}' is a {field.Type} field: only a radio group has buttons.", nameof(fields));
            else
                CheckBox(field.Name, field.Bounds);
            if (!(field.FontSize >= 0) || !double.IsFinite(field.FontSize))
                throw new ArgumentOutOfRangeException(nameof(fields), field.FontSize, $"The font size of '{field.Name}' is negative.");
            CheckText(field);
            switch (field.Type)
            {
                case PdfFieldType.Text or PdfFieldType.PushButton or PdfFieldType.Signature or PdfFieldType.RadioButton:
                    break;
                case PdfFieldType.ComboBox or PdfFieldType.ListBox:
                    if (field.Options.Count == 0)
                        throw new ArgumentException($"The choice field '{field.Name}' needs at least one option.", nameof(fields));
                    if (field.Value is { } choice && !field.Options.Contains(choice))
                        throw new ArgumentException($"'{choice}' is not one of the options of '{field.Name}'.", nameof(fields));
                    break;
                case PdfFieldType.CheckBox:
                    if (field.Options.Count > 1)
                        throw new ArgumentException($"The check box '{field.Name}' has one on-state, not {field.Options.Count}.", nameof(fields));
                    if (field.Value is { } state && !IsOn(field, state) && !IsOff(state))
                        throw new ArgumentException($"'{state}' is neither the on-state of '{field.Name}' nor off.", nameof(fields));
                    break;
                default:
                    throw new ArgumentException($"'{field.Name}' is a {field.Type} field, which this library does not add: text, check box, radio group, combo box, list box, push button and signature fields are added.", nameof(fields));
            }
        }
    }

    private static void CheckBox(string name, PdfRectangle b)
    {
        if (!(b.Width > 0 && b.Height > 0) || !double.IsFinite(b.Left + b.Right + b.Bottom + b.Top))
            throw new ArgumentOutOfRangeException("fields", b, $"The box of '{name}' has no area.");
    }

    private static void CheckRadio(PdfFieldDefinition field)
    {
        if (field.Bounds != default)
            throw new ArgumentException($"The radio group '{field.Name}' gives its buttons' boxes in Buttons, not Bounds.", "fields");
        if (field.Options.Count < 2 || field.Buttons.Count != field.Options.Count)
            throw new ArgumentException($"The radio group '{field.Name}' needs two or more export values in Options and a box for each in Buttons: it has {field.Options.Count} and {field.Buttons.Count}.", "fields");
        if (field.Options.Any(string.IsNullOrEmpty) || field.Options.Distinct(StringComparer.Ordinal).Count() != field.Options.Count)
            throw new ArgumentException($"The export values of the radio group '{field.Name}' are not distinct and non-empty.", "fields");
        if (field.Value is { } value && !field.Options.Contains(value))
            throw new ArgumentException($"'{value}' is not one of the export values of '{field.Name}'.", "fields");
        foreach (var button in field.Buttons)
            CheckBox(field.Name, button);
    }

    /// <summary>The settings only a text field has, and the combinations a text field cannot have (ISO 32000-1 Table 228).</summary>
    private static void CheckText(PdfFieldDefinition field)
    {
        if (field.Type != PdfFieldType.Text)
        {
            if (field.MaxLength != 0 || field.Comb || field.Password || field.RichText)
                throw new ArgumentException($"'{field.Name}' is a {field.Type} field: a maximum length, comb, password and rich text are for text fields.", "fields");
            return;
        }

        if (field.MaxLength < 0)
            throw new ArgumentOutOfRangeException("fields", field.MaxLength, $"The maximum length of '{field.Name}' is negative.");
        if (field.Comb && (field.MaxLength == 0 || field.Multiline || field.Password))
            throw new ArgumentException($"The comb field '{field.Name}' needs a maximum length, and takes one line, not a password.", "fields");
        if (field.Password && field.Multiline)
            throw new ArgumentException($"The password field '{field.Name}' takes one line.", "fields");
        if (field.MaxLength > 0 && field.Value is { } value && new System.Globalization.StringInfo(value).LengthInTextElements > field.MaxLength)
            throw new ArgumentException($"The first value of '{field.Name}' is longer than its {field.MaxLength} characters.", "fields");
    }

    public static PdfFieldError? Add(PdfEditSession session, IReadOnlyList<PdfFieldDefinition> fields, string? fontFamily)
    {
        var tree = FormTree.Read(session);
        foreach (var field in fields)
        {
            if (tree.Find(field.Name) is not null)
                return new PdfFieldError { Field = field.Name, Failure = PdfFieldFailure.AlreadyExists, Reason = $"The form already has a field named '{field.Name}'." };
        }

        // Read before anything is written: the pages' annotation lists and the form's fields and resources.
        var annots = new Dictionary<int, PdfArray>();
        foreach (var field in fields)
        {
            if (annots.ContainsKey(field.Page))
                continue;
            var list = new PdfArray();
            if (session.Get<PdfArray>(session.Pages[field.Page - 1].Dictionary, "Annots") is { } existing)
            {
                for (var i = 0; i < existing.Count; i++)
                    list.Add(existing[i]);
            }

            annots[field.Page] = list;
        }

        var form = FormObjects.Copy(tree.Form);
        var roots = new PdfArray();
        if (session.Get<PdfArray>(tree.Form, "Fields") is { } existingFields)
        {
            for (var i = 0; i < existingFields.Count; i++)
                roots.Add(existingFields[i]);
        }

        var resources = FormObjects.Copy(session.Get<PdfDictionary>(tree.Form, "DR"));
        var fonts = FormObjects.Copy(session.Get<PdfDictionary>(resources, "Font"));

        var appearances = new FieldAppearances(session, fontFamily);
        foreach (var field in fields)
        {
            if (field.Type == PdfFieldType.RadioButton)
            {
                roots.Add(RadioGroup(session, appearances, field, annots[field.Page]));
                continue;
            }

            var reference = session.Update.Add(Widget(session, appearances, field));
            roots.Add(reference);
            annots[field.Page].Add(reference);
        }

        appearances.Finish();
        if (fonts[TypingFont] is null)
        {
            fonts.Set(TypingFont, session.Update.Add(new PdfDictionary()
                .Set("Type", "Font").Set("Subtype", "Type1").Set("BaseFont", "Helvetica").Set("Encoding", "WinAnsiEncoding")));
        }

        resources.Set("Font", fonts);
        form.Set("Fields", roots).Set("DR", resources);
        if (form["DA"] is null)
            form.Set("DA", Da(0));

        if (session.Catalog["AcroForm"] is PdfIndirect indirect)
        {
            session.Update.Set(indirect.Reference, form);
        }
        else
        {
            var catalog = FormObjects.Copy(session.Catalog);
            catalog.Set("AcroForm", session.Update.Add(form));
            session.ReplaceCatalog(catalog);
        }

        foreach (var (page, list) in annots)
        {
            var entry = session.Pages[page - 1];
            entry.Dictionary.Set("Annots", list);
            session.Changed(entry);
        }

        return null;
    }

    private static PdfDictionary Widget(PdfEditSession session, FieldAppearances appearances, PdfFieldDefinition field)
    {
        var b = field.Bounds;
        var page = session.Pages[field.Page - 1];
        var widget = new PdfDictionary()
            .Set("Type", "Annot")
            .Set("Subtype", "Widget")
            .SetText("T", field.Name)
            .Set("Rect", PdfArray.OfNumbers(b.Left, b.Bottom, b.Right, b.Top))
            .Set("P", page.Reference)
            .Set("F", FieldFlags.AnnotationPrint)
            .Set("MK", new PdfDictionary().Set("BC", PdfArray.OfNumbers(0, 0, 0)));
        if (field.Tooltip is { } tooltip)
            widget.SetText("TU", tooltip);
        var flags = (field.ReadOnly ? FieldFlags.ReadOnly : 0) | (field.Required ? FieldFlags.Required : 0);
        var da = new DefaultAppearance(field.FontSize, 0, 0, 0);
        switch (field.Type)
        {
            case PdfFieldType.Text:
                flags |= (field.Multiline ? FieldFlags.Multiline : 0) | (field.Password ? FieldFlags.Password : 0)
                         | (field.Comb ? FieldFlags.Comb : 0) | (field.RichText ? FieldFlags.RichText : 0);
                widget.Set("FT", "Tx").Set("DA", Da(field.FontSize));
                if (field.MaxLength > 0)
                    widget.Set("MaxLen", field.MaxLength);
                var value = field.Value ?? "";
                if (value.Length > 0)
                {
                    widget.SetText("V", value);
                    if (field.RichText)
                        widget.SetText("RV", FormFiller.RichValue(value));
                }

                var shown = field.Password ? new string('*', new System.Globalization.StringInfo(value).LengthInTextElements) : value;
                widget.Set("AP", new PdfDictionary().Set("N", field.Comb
                    ? appearances.Comb(widget, b, shown, da, field.MaxLength)
                    : appearances.Text(widget, b, shown, da, 0, field.Multiline)));
                break;
            case PdfFieldType.ComboBox or PdfFieldType.ListBox:
                flags |= field.Type == PdfFieldType.ComboBox ? FieldFlags.Combo : 0;
                var options = new PdfArray(field.Options.Count);
                foreach (var option in field.Options)
                    options.Add(PdfString.FromText(option));
                widget.Set("FT", "Ch").Set("Opt", options).Set("DA", Da(field.FontSize));
                if (field.Value is { } choice)
                    widget.SetText("V", choice);
                var appearance = field.Type == PdfFieldType.ListBox
                    ? appearances.List(widget, b, field.Options, field.Value, da)
                    : appearances.Text(widget, b, field.Value ?? "", da, 0, false);
                widget.Set("AP", new PdfDictionary().Set("N", appearance));
                break;
            case PdfFieldType.CheckBox:
                var onState = OnState(field);
                var on = field.Value is { } v && IsOn(field, v);
                widget.Set("FT", "Btn").Set("DA", new PdfString("0 g"u8.ToArray()));
                widget.Set("AP", new PdfDictionary().Set("N", new PdfDictionary()
                    .Set(onState, appearances.CheckBox(widget, b, on: true, da))
                    .Set("Off", appearances.CheckBox(widget, b, on: false, da))));
                widget.Set("AS", on ? onState : "Off").Set("V", on ? onState : "Off");
                break;
            case PdfFieldType.PushButton:
                flags |= FieldFlags.PushButton;
                widget.Set("FT", "Btn").Set("AP", new PdfDictionary().Set("N", appearances.PushButton(widget, b)));
                break;
            default:
                widget.Set("FT", "Sig"); // left empty: a signer fills it
                break;
        }

        return widget.Set("Ff", flags);
    }

    /// <summary>
    ///     A radio group: one field whose kids are its buttons' widgets, each with its export value as its on-state, so no
    ///     <c>/Opt</c> is needed; a button can be turned off only by turning another on, as on a paper form. Returns the field.
    /// </summary>
    private static PdfReference RadioGroup(PdfEditSession session, FieldAppearances appearances, PdfFieldDefinition field, PdfArray annots)
    {
        var update = session.Update;
        var group = update.Allocate();
        var page = session.Pages[field.Page - 1];
        var kids = new PdfArray();
        var da = new DefaultAppearance(field.FontSize, 0, 0, 0);
        for (var i = 0; i < field.Buttons.Count; i++)
        {
            var b = field.Buttons[i];
            var state = field.Options[i];
            var widget = new PdfDictionary()
                .Set("Type", "Annot")
                .Set("Subtype", "Widget")
                .Set("Parent", group)
                .Set("Rect", PdfArray.OfNumbers(b.Left, b.Bottom, b.Right, b.Top))
                .Set("P", page.Reference)
                .Set("F", FieldFlags.AnnotationPrint)
                .Set("MK", new PdfDictionary().Set("BC", PdfArray.OfNumbers(0, 0, 0)))
                .Set("AS", field.Value == state ? state : "Off")
                .Set("AP", new PdfDictionary().Set("N", new PdfDictionary()
                    .Set(state, appearances.RadioButton(b, on: true, da))
                    .Set("Off", appearances.RadioButton(b, on: false, da))));
            var reference = update.Add(widget);
            kids.Add(reference);
            annots.Add(reference);
        }

        var dictionary = new PdfDictionary()
            .SetText("T", field.Name)
            .Set("FT", "Btn")
            .Set("Ff", FieldFlags.Radio | FieldFlags.NoToggleToOff | (field.ReadOnly ? FieldFlags.ReadOnly : 0) | (field.Required ? FieldFlags.Required : 0))
            .Set("DA", new PdfString("0 g"u8.ToArray()))
            .Set("V", field.Value ?? "Off")
            .Set("Kids", kids);
        if (field.Tooltip is { } tooltip)
            dictionary.SetText("TU", tooltip);
        update.Set(group, dictionary);
        return group;
    }

    private static string OnState(PdfFieldDefinition field) => field.Options.Count > 0 ? field.Options[0] : "Yes";

    private static bool IsOn(PdfFieldDefinition field, string value)
        => value == OnState(field) || value == "1" || value.Equals("yes", StringComparison.OrdinalIgnoreCase) || value.Equals("true", StringComparison.OrdinalIgnoreCase) || value.Equals("on", StringComparison.OrdinalIgnoreCase);

    private static bool IsOff(string value)
        => value is "" or "Off" or "0" || value.Equals("no", StringComparison.OrdinalIgnoreCase) || value.Equals("false", StringComparison.OrdinalIgnoreCase) || value.Equals("off", StringComparison.OrdinalIgnoreCase);

    private static PdfString Da(double size)
        => new(Encoding.ASCII.GetBytes($"/{TypingFont} {size.ToString("0.###", CultureInfo.InvariantCulture)} Tf 0 g"));
}
