using System.Runtime.CompilerServices;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Rendering;

/// <summary>
///     Which optional content (ISO 32000-1 §8.11) a page shows in the document's default configuration, <c>/OCProperties
///     /D</c>: every group on unless <c>/BaseState /OFF</c>, then those in <c>/OFF</c> off and those in <c>/ON</c> on. A
///     membership dictionary is visible as its <c>/VE</c> expression says, or else as its <c>/P</c> policy over its groups.
///     Usage entries and other configurations are not read.
/// </summary>
internal sealed class OptionalContent
{
    private const int MaxExpressionDepth = 16;

    private static readonly ConditionalWeakTable<PdfDictionary, OptionalContent> Read = [];

    private readonly PdfDocumentReader _reader;
    private readonly bool _baseOn;
    private readonly HashSet<PdfReference> _on = [];
    private readonly HashSet<PdfReference> _off = [];

    private OptionalContent(PdfDocumentReader reader)
    {
        _reader = reader;
        var configuration = reader.Get<PdfDictionary>(reader.Get<PdfDictionary>(reader.Catalog, "OCProperties"), "D");
        _baseOn = reader.Get<PdfName>(configuration, "BaseState")?.Value != "OFF";
        Collect(configuration, "ON", _on);
        Collect(configuration, "OFF", _off);
    }

    /// <summary>The visibility of <paramref name="reader" />'s document, read once and kept with its catalog.</summary>
    public static OptionalContent Of(PdfDocumentReader reader)
    {
        if (Read.TryGetValue(reader.Catalog, out var known))
            return known;
        var content = new OptionalContent(reader);
        Read.AddOrUpdate(reader.Catalog, content);
        return content;
    }

    /// <summary>
    ///     Whether content marked with <paramref name="value" />, an optional content group or membership dictionary as it is
    ///     written (a reference or the dictionary), is hidden. Anything else is shown.
    /// </summary>
    public bool Hides(PdfObject? value) => !Visible(value, 0);

    private bool Visible(PdfObject? value, int depth)
    {
        if (_reader.Resolve(value) is not PdfDictionary dictionary)
            return true;
        return _reader.Get<PdfName>(dictionary, "Type")?.Value switch
        {
            "OCG" => GroupOn(value),
            "OCMD" => MembershipVisible(dictionary, depth),
            _ => true,
        };
    }

    // A group written directly, not as an object of its own, cannot be named in /ON or /OFF: it has the base state.
    private bool GroupOn(PdfObject? value)
    {
        if (value is not PdfIndirect { Reference: var reference })
            return _baseOn;
        if (_off.Contains(reference))
            return false;
        return _baseOn || _on.Contains(reference);
    }

    private bool MembershipVisible(PdfDictionary membership, int depth)
    {
        if (membership["VE"] is { } expression && _reader.Resolve(expression) is PdfArray)
            return Evaluate(expression, depth);

        var groups = new List<PdfObject>();
        switch (_reader.Resolve(membership["OCGs"]))
        {
            case PdfDictionary:
                groups.Add(membership["OCGs"]!);
                break;
            case PdfArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    if (_reader.Resolve(array[i]) is PdfDictionary)
                        groups.Add(array[i]);
                }

                break;
        }

        if (groups.Count == 0)
            return true;
        var on = groups.Count(g => GroupOn(g));
        return _reader.Get<PdfName>(membership, "P")?.Value switch
        {
            "AllOn" => on == groups.Count,
            "AnyOff" => on < groups.Count,
            "AllOff" => on == 0,
            _ => on > 0,
        };
    }

    // A visibility expression (§8.11.2.2, Table 101): a group, or [/And e…], [/Or e…], [/Not e].
    private bool Evaluate(PdfObject expression, int depth)
    {
        if (depth > MaxExpressionDepth)
            return true;
        if (_reader.Resolve(expression) is not PdfArray { Count: > 0 } array || _reader.Resolve(array[0]) is not PdfName op)
            return GroupOn(expression);
        switch (op.Value)
        {
            case "Not":
                return array.Count < 2 || !Evaluate(array[1], depth + 1);
            case "And":
                for (var i = 1; i < array.Count; i++)
                {
                    if (!Evaluate(array[i], depth + 1))
                        return false;
                }

                return true;
            case "Or":
                for (var i = 1; i < array.Count; i++)
                {
                    if (Evaluate(array[i], depth + 1))
                        return true;
                }

                return array.Count < 2;
            default:
                return true;
        }
    }

    private void Collect(PdfDictionary? configuration, string key, HashSet<PdfReference> into)
    {
        if (_reader.Get<PdfArray>(configuration, key) is not { } groups)
            return;
        for (var i = 0; i < groups.Count; i++)
        {
            if (groups[i] is PdfIndirect { Reference: var reference })
                into.Add(reference);
        }
    }
}
