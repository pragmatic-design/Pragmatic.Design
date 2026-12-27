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
            var b = field.Bounds;
            if (!(b.Width > 0 && b.Height > 0) || !double.IsFinite(b.Left + b.Right + b.Bottom + b.Top))
                throw new ArgumentOutOfRangeException(nameof(fields), b, $"The box of '{field.Name}' has no area.");
            if (!(field.FontSize >= 0) || !double.IsFinite(field.FontSize))
                throw new ArgumentOutOfRangeException(nameof(fields), field.FontSize, $"The font size of '{field.Name}' is negative.");
            ArgumentNullException.ThrowIfNull(field.Options, nameof(fields));
            switch (field.Type)
            {
                case PdfFieldType.Text or PdfFieldType.PushButton or PdfFieldType.Signature:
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
                    throw new ArgumentException($"'{field.Name}' is a {field.Type} field, which this library does not add: text, check box, combo box, list box, push button and signature fields are added.", nameof(fields));
            }
        }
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
                flags |= field.Multiline ? FieldFlags.Multiline : 0;
                widget.Set("FT", "Tx").Set("DA", Da(field.FontSize));
                if (field.Value is { Length: > 0 } text)
                    widget.SetText("V", text);
                widget.Set("AP", new PdfDictionary().Set("N", appearances.Text(widget, b, field.Value ?? "", da, 0, field.Multiline)));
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

    private static string OnState(PdfFieldDefinition field) => field.Options.Count > 0 ? field.Options[0] : "Yes";

    private static bool IsOn(PdfFieldDefinition field, string value)
        => value == OnState(field) || value == "1" || value.Equals("yes", StringComparison.OrdinalIgnoreCase) || value.Equals("true", StringComparison.OrdinalIgnoreCase) || value.Equals("on", StringComparison.OrdinalIgnoreCase);

    private static bool IsOff(string value)
        => value is "" or "Off" or "0" || value.Equals("no", StringComparison.OrdinalIgnoreCase) || value.Equals("false", StringComparison.OrdinalIgnoreCase) || value.Equals("off", StringComparison.OrdinalIgnoreCase);

    private static PdfString Da(double size)
        => new(Encoding.ASCII.GetBytes($"/{TypingFont} {size.ToString("0.###", CultureInfo.InvariantCulture)} Tf 0 g"));
}
