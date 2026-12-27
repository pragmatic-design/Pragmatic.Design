using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Forms;

/// <summary>
///     The field tree of a document's form (ISO 32000-1 §12.7.3), as the edits left it, flattened to its terminal fields with
///     their inherited attributes and widgets. Each field dictionary is visited once, so a tree that names a field among its own
///     kids, however often, costs what the file holds.
/// </summary>
internal sealed class FormTree
{
    private const int MaxDepth = 32;

    private readonly PdfEditSession _session;
    private readonly PdfDictionary? _form;
    private readonly Dictionary<int, PdfReference> _parents = []; // object number → parent field
    private readonly Dictionary<int, int> _pageOfWidget = [];
    private readonly HashSet<int> _visited = [];

    private FormTree(PdfEditSession session)
    {
        _session = session;
        for (var p = 0; p < session.Pages.Count; p++)
        {
            if (session.Get<PdfArray>(session.Pages[p].Dictionary, "Annots") is not { } annots)
                continue;
            for (var i = 0; i < annots.Count; i++)
            {
                if (annots[i] is PdfIndirect widget)
                    _pageOfWidget.TryAdd(widget.Reference.Number, p + 1);
            }
        }

        _form = session.Get<PdfDictionary>(session.Catalog, "AcroForm");
        if (session.Get<PdfArray>(_form, "Fields") is { } roots)
        {
            for (var i = 0; i < roots.Count; i++)
            {
                if (roots[i] is PdfIndirect root)
                    Walk(root.Reference, null, "", 0);
            }
        }
    }

    /// <summary>The form dictionary, as the edits left it; null when the document has no form.</summary>
    public PdfDictionary? Form => _form;

    /// <summary>The terminal fields, in tree order.</summary>
    public List<FormFieldNode> Nodes { get; } = [];

    public List<PdfFormField> Fields => Nodes.ConvertAll(static n => n.Field);

    public static FormTree Read(PdfEditSession session) => new(session);

    /// <summary>The field of that full name; null when the form has none.</summary>
    public FormFieldNode? Find(string name) => Nodes.Find(n => string.Equals(n.Field.Name, name, StringComparison.Ordinal));

    /// <summary>The appearance states a widget has: the keys of its normal appearance's dictionary of states, Off included.</summary>
    public List<string> StatesOf(PdfReference widget)
    {
        var states = new List<string>();
        if (_session.Lookup(widget) is PdfDictionary w
            && _session.Get<PdfDictionary>(w, "AP") is { } ap
            && _session.Resolve(ap["N"]) is PdfDictionary normal and not PdfStream)
        {
            foreach (var (key, _) in normal.Entries)
                states.Add(key.Value);
        }

        return states;
    }

    /// <summary>A text attribute (<c>/DA</c>) from the field, its ancestors or the form.</summary>
    public string? InheritedString(PdfReference reference, string key)
        => Inherited(reference, key) is PdfString s ? System.Text.Encoding.Latin1.GetString(s.Bytes.Span) : null;

    public int InheritedInteger(PdfReference reference, string key, int fallback)
        => Inherited(reference, key) is PdfNumber n && double.IsFinite(n.Value) ? (int)Math.Clamp(n.Value, int.MinValue, int.MaxValue) : fallback;

    private void Walk(PdfReference reference, PdfReference? parent, string prefix, int depth)
    {
        if (depth > MaxDepth || !_visited.Add(reference.Number) || _session.Lookup(reference) is not PdfDictionary node)
            return;
        _session.Reader.Budget.CheckTime();
        if (parent is { } p)
            _parents[reference.Number] = p;
        var partial = _session.Get<PdfString>(node, "T") is { } t ? PdfTextString.Decode(t.Bytes.Span) : null;
        var name = partial is null ? prefix : prefix.Length == 0 ? partial : prefix + "." + partial;

        var kids = _session.Get<PdfArray>(node, "Kids");
        var kidsAreFields = false;
        for (var i = 0; kids is not null && i < kids.Count; i++)
        {
            // A kid already walked (this field itself, named again) is no new field below this one.
            if (kids[i] is PdfIndirect kid && !_visited.Contains(kid.Reference.Number)
                && _session.Lookup(kid.Reference) is PdfDictionary kidDictionary && kidDictionary["T"] is not null)
                kidsAreFields = true;
        }

        if (kidsAreFields)
        {
            for (var i = 0; i < kids!.Count; i++)
            {
                if (kids[i] is PdfIndirect kid)
                    Walk(kid.Reference, reference, name, depth + 1);
            }

            return;
        }

        // A terminal field: its widgets are its kids, or itself when the two are merged in one dictionary.
        var widgets = new List<PdfReference>();
        if (kids is not null)
        {
            for (var i = 0; i < kids.Count; i++)
            {
                if (kids[i] is PdfIndirect kid && kid.Reference.Number != reference.Number && _visited.Add(kid.Reference.Number))
                {
                    widgets.Add(kid.Reference);
                    _parents[kid.Reference.Number] = reference;
                }
            }
        }
        else
        {
            widgets.Add(reference);
        }

        Nodes.Add(Node(reference, name, widgets));
    }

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
                foreach (var widget in widgets)
                {
                    foreach (var state in StatesOf(widget))
                    {
                        if (state != "Off" && !options.Contains(state))
                            options.Add(state);
                    }
                }

                value = Inherited(reference, "V") is PdfName on && on.Value != "Off" ? on.Value : null;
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
                value = Inherited(reference, "V") is PdfString text ? PdfTextString.Decode(text.Bytes.Span) : null;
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
            Multiline = type == PdfFieldType.Text && (flags & FieldFlags.Multiline) != 0,
        };
        return new FormFieldNode(field, reference, widgets, flags);
    }

    internal PdfRectangle Bounds(PdfArray rect)
    {
        Span<double> v = stackalloc double[4];
        for (var i = 0; i < 4; i++)
            v[i] = _session.Resolve(rect[i]) is PdfNumber n && double.IsFinite(n.Value) ? n.Value : 0;
        return PdfRectangle.FromCorners(v[0], v[1], v[2], v[3]);
    }

    /// <summary>An attribute from the field or the nearest ancestor that has it; <c>/DA</c> and <c>/Q</c> last from the form.</summary>
    private PdfObject? Inherited(PdfReference reference, string key)
    {
        var current = reference;
        for (var hops = 0; hops <= MaxDepth; hops++)
        {
            if (_session.Lookup(current) is PdfDictionary node && node[key] is { } value)
                return _session.Resolve(value);
            if (!_parents.TryGetValue(current.Number, out var parent))
                break;
            current = parent;
        }

        return key is "DA" or "Q" ? _session.Resolve(_form?[key]) : null;
    }
}
