using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Forms;

internal sealed partial class FormTree
{
    private Dictionary<int, int>? _calculationOrder;

    /// <summary>
    ///     Each widget of a check box or radio group with its on-state and the value it exports: the entry of the field's
    ///     <c>/Opt</c> at the widget's place when the field lists export values, the on-state otherwise. A widget with no
    ///     on-state has none.
    /// </summary>
    public List<(PdfReference Widget, string? State, string? Export)> Buttons(FormFieldNode node) => Buttons(node.Reference, node.Widgets);

    /// <summary>The on-state a check box or radio group holds (<c>/V</c>), as a name; null when it is off.</summary>
    public string? StateOf(FormFieldNode node) => StateOf(node.Reference);

    private List<(PdfReference Widget, string? State, string? Export)> Buttons(PdfReference field, List<PdfReference> widgets)
    {
        var opt = Inherited(field, "Opt") as PdfArray;
        var buttons = new List<(PdfReference, string?, string?)>(widgets.Count);
        for (var i = 0; i < widgets.Count; i++)
        {
            var state = StatesOf(widgets[i]).Find(static s => s != "Off");
            var export = opt is not null && i < opt.Count && _session.Resolve(opt[i]) is PdfString s ? PdfTextString.Decode(s.Bytes.Span) : state;
            buttons.Add((widgets[i], state, state is null ? null : export));
        }

        return buttons;
    }

    private string? StateOf(PdfReference field) => Inherited(field, "V") is PdfName on && on.Value != "Off" ? on.Value : null;

    private FormFieldNode Node(PdfReference reference, string name, List<PdfReference> widgets)
    {
        var flags = InheritedInteger(reference, "Ff", 0);
        var type = (Inherited(reference, "FT") as PdfName)?.Value switch
        {
            "Tx" => PdfFieldType.Text,
            "Btn" when (flags & FieldFlags.PushButton) != 0 => PdfFieldType.PushButton,
            "Btn" when (flags & FieldFlags.Radio) != 0 => PdfFieldType.RadioButton,
            "Btn" => PdfFieldType.CheckBox,
            "Ch" when (flags & FieldFlags.Combo) != 0 => PdfFieldType.ComboBox,
            "Ch" => PdfFieldType.ListBox,
            "Sig" => PdfFieldType.Signature,
            _ => PdfFieldType.Unknown,
        };
        var options = new List<string>();
        string? value = null;
        switch (type)
        {
            case PdfFieldType.CheckBox or PdfFieldType.RadioButton:
                var on = StateOf(reference);
                foreach (var (_, state, export) in Buttons(reference, widgets))
                {
                    if (export is not null && !options.Contains(export))
                        options.Add(export);
                    if (on is not null && state == on)
                        value ??= export;
                }

                value ??= on; // a state no widget draws is still the value the field holds
                break;
            case PdfFieldType.ComboBox or PdfFieldType.ListBox:
                if (Inherited(reference, "Opt") is PdfArray opt)
                {
                    for (var i = 0; i < opt.Count; i++)
                    {
                        // An option is its text, or a pair of the value exported and the text shown.
                        var item = _session.Resolve(opt[i]);
                        if (item is PdfString s)
                            options.Add(PdfTextString.Decode(s.Bytes.Span));
                        else if (item is PdfArray { Count: > 1 } pair && _session.Resolve(pair[1]) is PdfString shown)
                            options.Add(PdfTextString.Decode(shown.Bytes.Span));
                    }
                }

                value = Inherited(reference, "V") switch
                {
                    PdfString s => PdfTextString.Decode(s.Bytes.Span),
                    PdfArray { Count: > 0 } a when _session.Resolve(a[0]) is PdfString first => PdfTextString.Decode(first.Bytes.Span),
                    _ => null,
                };
                break;
            case PdfFieldType.Text:
                value = Inherited(reference, "V") switch
                {
                    PdfString text => PdfTextString.Decode(text.Bytes.Span),
                    PdfStream stream => PdfTextString.Decode(stream.Decode().Span), // a text stream, as some producers write a long value
                    _ => null,
                };
                break;
        }

        PdfRectangle? bounds = null;
        var page = 0;
        foreach (var widget in widgets)
        {
            if (_session.Lookup(widget) is PdfDictionary w && _session.Get<PdfArray>(w, "Rect") is { Count: 4 } rect)
            {
                bounds ??= Bounds(rect);
                if (page == 0)
                    page = _pageOfWidget.GetValueOrDefault(widget.Number);
            }
        }

        var actions = FieldActions.Read(_session, reference, widgets);
        var isText = type == PdfFieldType.Text;
        var (minimum, maximum) = FieldScripts.Range(FieldActions.Script(actions, PdfFieldTrigger.Validate));
        var field = new PdfFormField
        {
            Name = name,
            Type = type,
            Value = value,
            Options = options,
            Page = page,
            Bounds = bounds,
            ReadOnly = (flags & FieldFlags.ReadOnly) != 0,
            Required = (flags & FieldFlags.Required) != 0,
            Multiline = isText && (flags & FieldFlags.Multiline) != 0,
            MaxLength = isText ? Math.Max(0, InheritedInteger(reference, "MaxLen", 0)) : 0,
            Comb = isText && (flags & (FieldFlags.Comb | FieldFlags.Multiline | FieldFlags.Password | FieldFlags.FileSelect)) == FieldFlags.Comb
                        && InheritedInteger(reference, "MaxLen", 0) > 0,
            Password = isText && (flags & FieldFlags.Password) != 0,
            RichText = isText && (flags & FieldFlags.RichText) != 0,
            RichValue = isText ? RichValueOf(reference) : null,
            Format = isText ? FieldScripts.Format(FieldActions.Script(actions, PdfFieldTrigger.Format)) : null,
            Minimum = minimum,
            Maximum = maximum,
            CalculationOrder = CalculationIndex(reference),
            Actions = actions,
        };
        return new FormFieldNode(field, reference, widgets, flags);
    }

    private string? RichValueOf(PdfReference reference) => Inherited(reference, "RV") switch
    {
        PdfString s => PdfTextString.Decode(s.Bytes.Span),
        PdfStream stream => PdfTextString.Decode(stream.Decode().Span),
        _ => null,
    };

    private int? CalculationIndex(PdfReference reference)
    {
        if (_calculationOrder is null)
        {
            _calculationOrder = [];
            if (_session.Get<PdfArray>(_form, "CO") is { } order)
            {
                for (var i = 0; i < order.Count; i++)
                {
                    if (order[i] is PdfIndirect entry)
                        _calculationOrder.TryAdd(entry.Reference.Number, _calculationOrder.Count);
                }
            }
        }

        return _calculationOrder.TryGetValue(reference.Number, out var index) ? index : null;
    }
}
