namespace Pragmatic.Imaging.Codecs.Svg.Css;

/// <summary>A compound selector: a type or <c>*</c>, then ids, classes, attribute tests and <c>:first-child</c>, all of which must hold.</summary>
internal sealed class CssCompound
{
    private string? _type;
    private readonly List<string> _ids = [];
    private readonly List<string> _classes = [];
    private readonly List<(string Name, string Operator, string Value)> _attributes = [];
    private bool _firstChild;

    public int Specificity => _ids.Count * 10000 + (_classes.Count + _attributes.Count + (_firstChild ? 1 : 0)) * 100 + (_type is null ? 0 : 1);

    /// <summary>The compound at <paramref name="i" />, which moves past it; null when it is not one this subset reads.</summary>
    public static CssCompound? Parse(ReadOnlySpan<char> text, ref int i)
    {
        var compound = new CssCompound();
        var any = false;
        if (i < text.Length && text[i] == '*')
        {
            i++;
            any = true;
        }
        else if (Identifier(text, ref i) is { } type)
        {
            compound._type = type;
            any = true;
        }

        while (i < text.Length)
        {
            var c = text[i];
            if (c == '#')
            {
                i++;
                if (Identifier(text, ref i) is not { } id)
                    return null;
                compound._ids.Add(id);
            }
            else if (c == '.')
            {
                i++;
                if (Identifier(text, ref i) is not { } name)
                    return null;
                compound._classes.Add(name);
            }
            else if (c == '[')
            {
                var close = text[i..].IndexOf(']');
                if (close < 0 || Attribute(text.Slice(i + 1, close - 1)) is not { } test)
                    return null;
                compound._attributes.Add(test);
                i += close + 1;
            }
            else if (c == ':')
            {
                i++;
                if (Identifier(text, ref i) is not "first-child")
                    return null;
                compound._firstChild = true;
            }
            else
            {
                break;
            }

            any = true;
        }

        return any ? compound : null;
    }

    public bool Matches(SvgElement element)
    {
        if (_type is not null && _type != element.Name)
            return false;
        foreach (var id in _ids)
        {
            if (element.Id != id)
                return false;
        }

        foreach (var name in _classes)
        {
            if (!element.Classes.Contains(name))
                return false;
        }

        foreach (var (name, op, value) in _attributes)
        {
            if (element.Attribute(name) is not { } actual || !Holds(op, actual, value))
                return false;
        }

        return !_firstChild || element.Index == 0;
    }

    private static bool Holds(string op, string actual, string value) => op switch
    {
        "" => true,
        "=" => actual == value,
        "~=" => actual.Split([' ', '\t', '\n'], StringSplitOptions.RemoveEmptyEntries).Contains(value),
        "|=" => actual == value || actual.StartsWith(value + "-", StringComparison.Ordinal),
        "^=" => value.Length > 0 && actual.StartsWith(value, StringComparison.Ordinal),
        "$=" => value.Length > 0 && actual.EndsWith(value, StringComparison.Ordinal),
        "*=" => value.Length > 0 && actual.Contains(value, StringComparison.Ordinal),
        _ => false,
    };

    private static (string, string, string)? Attribute(ReadOnlySpan<char> inner)
    {
        inner = inner.Trim();
        var eq = inner.IndexOf('=');
        if (eq < 0)
            return inner.Length > 0 ? (inner.ToString(), "", "") : null;
        var opStart = eq > 0 && "~|^$*".Contains(inner[eq - 1]) ? eq - 1 : eq;
        var name = inner[..opStart].Trim().ToString();
        var op = inner[opStart..(eq + 1)].ToString();
        var value = inner[(eq + 1)..].Trim();
        if (value.Length >= 2 && (value[0] == '"' || value[0] == '\'') && value[^1] == value[0])
            value = value[1..^1];
        return name.Length > 0 ? (name, op, value.ToString()) : null;
    }

    private static string? Identifier(ReadOnlySpan<char> text, ref int i)
    {
        var start = i;
        while (i < text.Length && (char.IsAsciiLetterOrDigit(text[i]) || text[i] is '-' or '_' || text[i] > 127))
            i++;
        return i > start ? text[start..i].ToString() : null;
    }
}
