using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Forms;

/// <summary>
///     The actions of a field and its widgets (ISO 32000-1 §12.6.3, Tables 194 and 196), read and never run: the field's
///     additional actions, then each widget's activation action and additional actions, an action's <c>/Next</c> chain
///     following it under the same trigger. A dictionary both field and widget is read once.
/// </summary>
internal static class FieldActions
{
    private const int MaxChain = 32;

    private static readonly (string Key, PdfFieldTrigger Trigger)[] Keys =
    [
        ("K", PdfFieldTrigger.Keystroke), ("F", PdfFieldTrigger.Format), ("V", PdfFieldTrigger.Validate), ("C", PdfFieldTrigger.Calculate),
        ("E", PdfFieldTrigger.Enter), ("X", PdfFieldTrigger.Exit), ("D", PdfFieldTrigger.MouseDown), ("U", PdfFieldTrigger.MouseUp),
        ("Fo", PdfFieldTrigger.Focus), ("Bl", PdfFieldTrigger.Blur), ("PO", PdfFieldTrigger.PageOpen), ("PC", PdfFieldTrigger.PageClose),
        ("PV", PdfFieldTrigger.PageVisible), ("PI", PdfFieldTrigger.PageInvisible),
    ];

    public static List<PdfFieldAction> Read(PdfEditSession session, PdfReference field, List<PdfReference> widgets)
    {
        var actions = new List<PdfFieldAction>();
        var seen = new HashSet<int>();
        From(session, field, actions, seen);
        foreach (var widget in widgets)
            From(session, widget, actions, seen);
        return actions;
    }

    /// <summary>The script of the first action under <paramref name="trigger" />; null when there is none or it is not JavaScript.</summary>
    public static string? Script(IReadOnlyList<PdfFieldAction> actions, PdfFieldTrigger trigger)
    {
        foreach (var action in actions)
        {
            if (action.Trigger == trigger)
                return action.Script;
        }

        return null;
    }

    private static void From(PdfEditSession session, PdfReference owner, List<PdfFieldAction> actions, HashSet<int> seen)
    {
        if (!seen.Add(owner.Number) || session.Lookup(owner) is not PdfDictionary dictionary)
            return;
        if (session.Resolve(dictionary["A"]) is PdfDictionary activate)
            Chain(session, activate, PdfFieldTrigger.Activate, actions);
        if (session.Get<PdfDictionary>(dictionary, "AA") is not { } additional)
            return;
        foreach (var (key, trigger) in Keys)
        {
            if (session.Resolve(additional[key]) is PdfDictionary action)
                Chain(session, action, trigger, actions);
        }
    }

    private static void Chain(PdfEditSession session, PdfDictionary first, PdfFieldTrigger trigger, List<PdfFieldAction> actions)
    {
        var pending = new Queue<PdfDictionary>();
        pending.Enqueue(first);
        var visited = new HashSet<PdfDictionary>(ReferenceEqualityComparer.Instance);
        while (pending.Count > 0 && visited.Count < MaxChain)
        {
            var action = pending.Dequeue();
            if (!visited.Add(action))
                continue;
            actions.Add(Action(session, action, trigger));
            switch (session.Resolve(action["Next"]))
            {
                case PdfDictionary next:
                    pending.Enqueue(next);
                    break;
                case PdfArray list:
                    for (var i = 0; i < list.Count; i++)
                    {
                        if (session.Resolve(list[i]) is PdfDictionary item)
                            pending.Enqueue(item);
                    }

                    break;
            }
        }
    }

    private static PdfFieldAction Action(PdfEditSession session, PdfDictionary action, PdfFieldTrigger trigger)
    {
        var kind = session.Get<PdfName>(action, "S")?.Value ?? "";
        string? script = null;
        string? target = null;
        switch (kind)
        {
            case "JavaScript":
                script = session.Resolve(action["JS"]) switch
                {
                    PdfString s => FieldScripts.Decode(s.Bytes.Span),
                    PdfStream stream => FieldScripts.Decode(stream.Decode().Span),
                    _ => null,
                };
                break;
            case "URI":
                target = session.Get<PdfString>(action, "URI") is { } uri ? System.Text.Encoding.ASCII.GetString(uri.Bytes.Span) : null;
                break;
            case "SubmitForm" or "ImportData":
                target = session.Resolve(action["F"]) switch
                {
                    PdfString s => PdfTextString.Decode(s.Bytes.Span),
                    PdfDictionary spec when session.Resolve(spec["UF"] ?? spec["F"]) is PdfString s => PdfTextString.Decode(s.Bytes.Span),
                    _ => null,
                };
                break;
        }

        return new PdfFieldAction { Trigger = trigger, Kind = kind, Script = script, Target = target };
    }
}
