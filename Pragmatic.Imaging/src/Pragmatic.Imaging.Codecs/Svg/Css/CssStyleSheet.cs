namespace Pragmatic.Imaging.Codecs.Svg.Css;

/// <summary>
///     The rules of a style sheet, in order: each selector of a comma-separated list a rule of its own with the block's
///     declarations. Comments are dropped; an at-rule is skipped with its block (<c>@import</c> is never fetched).
/// </summary>
internal sealed class CssStyleSheet
{
    public List<CssRule> Rules { get; } = [];

    public void Add(string text)
    {
        var css = StripComments(text);
        var i = 0;
        while (i < css.Length)
        {
            while (i < css.Length && (SvgScanner.IsSpace(css[i]) || css[i] is '<' or '!' or '-' or '>'))
                i++;
            if (i >= css.Length)
                break;
            if (css[i] == '@')
            {
                i = SkipAtRule(css, i);
                continue;
            }

            var open = css.IndexOf('{', i);
            if (open < 0)
                break;
            var close = css.IndexOf('}', open);
            if (close < 0)
                close = css.Length;
            var declarations = CssDeclaration.ParseBlock(css.AsSpan(open + 1, close - open - 1));
            foreach (var part in css[i..open].Split(','))
            {
                // A list with one invalid selector is dropped whole, as CSS does; the rest still parse alone here, so
                // check them all first.
                if (CssSelector.Parse(part) is null)
                {
                    declarations = [];
                    break;
                }
            }

            if (declarations.Count > 0)
            {
                foreach (var part in css[i..open].Split(','))
                    Rules.Add(new CssRule(CssSelector.Parse(part)!, declarations, Rules.Count));
            }

            i = close + 1;
        }
    }

    private static int SkipAtRule(string css, int i)
    {
        var semicolon = css.IndexOf(';', i);
        var open = css.IndexOf('{', i);
        if (open < 0 || (semicolon >= 0 && semicolon < open))
            return semicolon < 0 ? css.Length : semicolon + 1;
        var depth = 0;
        for (var k = open; k < css.Length; k++)
        {
            if (css[k] == '{')
                depth++;
            else if (css[k] == '}' && --depth == 0)
                return k + 1;
        }

        return css.Length;
    }

    internal static string StripComments(string text)
    {
        var start = text.IndexOf("/*", StringComparison.Ordinal);
        if (start < 0)
            return text;
        var result = new System.Text.StringBuilder(text.Length);
        var i = 0;
        while (start >= 0)
        {
            result.Append(text, i, start - i);
            var end = text.IndexOf("*/", start + 2, StringComparison.Ordinal);
            i = end < 0 ? text.Length : end + 2;
            start = i < text.Length ? text.IndexOf("/*", i, StringComparison.Ordinal) : -1;
        }

        if (i < text.Length)
            result.Append(text, i, text.Length - i);
        return result.ToString();
    }
}
