namespace Pragmatic.Imaging.Codecs.Svg.Css;

/// <summary>One <c>name: value</c> of a rule or a <c>style</c> attribute, its name lower-cased, its value trimmed.</summary>
internal readonly record struct CssDeclaration(string Name, string Value, bool Important)
{
    /// <summary>
    ///     The declarations of a block: split at semicolons outside quotes and parentheses, a declaration with no colon or no
    ///     name dropped, <c>!important</c> read off the end of the value.
    /// </summary>
    public static List<CssDeclaration> ParseBlock(ReadOnlySpan<char> block)
    {
        var declarations = new List<CssDeclaration>();
        var start = 0;
        var depth = 0;
        var quote = '\0';
        for (var i = 0; i <= block.Length; i++)
        {
            var c = i < block.Length ? block[i] : ';';
            if (quote != '\0')
            {
                if (c == quote)
                    quote = '\0';
                continue;
            }

            switch (c)
            {
                case '"' or '\'':
                    quote = c;
                    break;
                case '(':
                    depth++;
                    break;
                case ')':
                    depth = Math.Max(0, depth - 1);
                    break;
                case ';' when depth == 0:
                    if (Parse(block[start..Math.Min(i, block.Length)]) is { } declaration)
                        declarations.Add(declaration);
                    start = i + 1;
                    break;
            }
        }

        return declarations;
    }

    private static CssDeclaration? Parse(ReadOnlySpan<char> text)
    {
        var colon = text.IndexOf(':');
        if (colon <= 0)
            return null;
        var name = text[..colon].Trim();
        var value = text[(colon + 1)..].Trim();
        if (name.Length == 0 || value.Length == 0)
            return null;
        var important = false;
        var bang = value.LastIndexOf('!');
        if (bang >= 0 && value[(bang + 1)..].Trim().Equals("important", StringComparison.OrdinalIgnoreCase))
        {
            important = true;
            value = value[..bang].TrimEnd();
        }

        return new CssDeclaration(name.ToString().ToLowerInvariant(), value.ToString(), important);
    }
}
