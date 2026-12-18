using System.Collections.Generic;
using System.Text;

namespace Pragmatic.Persistence.DisplayNames;

/// <summary>
///     The text of a <c>[HasDisplayName]</c> pattern and its parts: <c>@Code</c> and <c>@Customer.Name</c> are tokens (names of
///     letters, digits and <c>_</c>, joined by dots), <c>@{CustomFields.my-field}</c> is a token of any characters but <c>}</c>, <c>@@</c> is the
///     character <c>@</c>, and the rest is text written as it is.
/// </summary>
/// <remarks>
///     Linked into Pragmatic.SourceGenerator as source, internal there, so the pattern an attribute declares is read by the same rules a
///     tenant's is, at compile time. The parts are stored as JSON (<see cref="ToJson" />): <c>[{"t":"Code"},{"l":" - "}]</c>, which every
///     dialect expands in order.
/// </remarks>
#if PRAGMATIC_SOURCE_GENERATOR
internal
#else
public
#endif
    static class DisplayNamePatterns
{
    /// <summary>The longest pattern a tenant may write.</summary>
    public const int MaxLength = 512;

    /// <summary>
    ///     The parts of <paramref name="text" />, in order, adjacent text joined; false with the reason when the text is not a pattern (empty, too
    ///     long, an <c>@</c> that starts no token, an unclosed <c>@{</c>).
    /// </summary>
    public static bool TryParse(string? text, out List<DisplayNamePart> parts, out string? problem)
    {
        parts = new List<DisplayNamePart>();
        problem = null;
        if (string.IsNullOrEmpty(text))
        {
            problem = "a pattern needs at least one part";
            return false;
        }

        if (text!.Length > MaxLength)
        {
            problem = $"a pattern is at most {MaxLength} characters";
            return false;
        }

        var literal = new StringBuilder();
        var at = 0;
        while (at < text.Length)
        {
            var c = text[at];
            if (c != '@')
            {
                literal.Append(c);
                at++;
                continue;
            }

            if (at + 1 < text.Length && text[at + 1] == '@')
            {
                literal.Append('@');
                at += 2;
                continue;
            }

            string token;
            if (at + 1 < text.Length && text[at + 1] == '{')
            {
                var close = text.IndexOf('}', at + 2);
                if (close < 0 || close == at + 2)
                {
                    problem = close < 0 ? $"the token at {at} opens '@{{' and never closes it" : $"the token at {at} is empty";
                    return false;
                }

                token = text.Substring(at + 2, close - at - 2);
                at = close + 1;
            }
            else
            {
                var end = NameEnd(text, at + 1);
                if (end == at + 1)
                {
                    problem = $"the '@' at {at} starts no token: write '@@' for the character";
                    return false;
                }

                // A dot joins a further name; one that does not ends the token and is text.
                while (end < text.Length && text[end] == '.' && NameEnd(text, end + 1) > end + 1)
                    end = NameEnd(text, end + 1);
                token = text.Substring(at + 1, end - at - 1);
                at = end;
            }

            if (literal.Length > 0)
            {
                parts.Add(new DisplayNamePart(false, literal.ToString()));
                literal.Clear();
            }

            parts.Add(new DisplayNamePart(true, token));
        }

        if (literal.Length > 0)
            parts.Add(new DisplayNamePart(false, literal.ToString()));
        return true;
    }

    /// <summary>The tokens of <paramref name="parts" /> no name in <paramref name="known" /> matches, in order of appearance.</summary>
    public static List<string> UnknownTokens(IEnumerable<DisplayNamePart> parts, ICollection<string> known)
    {
        var unknown = new List<string>();
        foreach (var part in parts)
        {
            if (part.IsToken && !known.Contains(part.Value) && !unknown.Contains(part.Value))
                unknown.Add(part.Value);
        }

        return unknown;
    }

    /// <summary>The parts as the pattern table stores them: <c>[{"t":"Code"},{"l":" - "}]</c>.</summary>
    public static string ToJson(IEnumerable<DisplayNamePart> parts)
    {
        var json = new StringBuilder("[");
        foreach (var part in parts)
        {
            if (json.Length > 1)
                json.Append(',');
            json.Append(part.IsToken ? "{\"t\":" : "{\"l\":");
            AppendString(json, part.Value);
            json.Append('}');
        }

        return json.Append(']').ToString();
    }

    private static int NameEnd(string text, int start)
    {
        if (start >= text.Length || !IsNameStart(text[start]))
            return start;
        var end = start + 1;
        while (end < text.Length && (IsNameStart(text[end]) || text[end] is >= '0' and <= '9'))
            end++;
        return end;
    }

    private static bool IsNameStart(char c) => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '_';

    private static void AppendString(StringBuilder json, string value)
    {
        json.Append('"');
        foreach (var c in value)
        {
            switch (c)
            {
                case '"': json.Append("\\\""); break;
                case '\\': json.Append("\\\\"); break;
                case '\n': json.Append("\\n"); break;
                case '\r': json.Append("\\r"); break;
                case '\t': json.Append("\\t"); break;
                case '@' or '-' or '{' or '}': json.Append("\\u").Append(((int)c).ToString("x4")); break;
                default:
                    if (c < ' ')
                        json.Append("\\u").Append(((int)c).ToString("x4"));
                    else
                        json.Append(c);
                    break;
            }
        }

        json.Append('"');
    }
}
