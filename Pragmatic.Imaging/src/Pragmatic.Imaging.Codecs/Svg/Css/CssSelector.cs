namespace Pragmatic.Imaging.Codecs.Svg.Css;

/// <summary>
///     A selector of the subset SVG files use: compound selectors of a type or <c>*</c>, an id, classes, attribute tests
///     (<c>[a]</c>, <c>=</c>, <c>~=</c>, <c>|=</c>, <c>^=</c>, <c>$=</c>, <c>*=</c>) and <c>:first-child</c>, joined by the
///     descendant (white space) and child (<c>&gt;</c>) combinators. Anything else makes the selector invalid, and its
///     rule is dropped, as CSS drops it.
/// </summary>
internal sealed class CssSelector
{
    // Rightmost first: each compound, and how it relates to the one after it in this list (its left neighbour).
    private readonly List<(CssCompound Compound, char Combinator)> _parts;

    private CssSelector(List<(CssCompound, char)> parts, int specificity)
    {
        _parts = parts;
        Specificity = specificity;
    }

    /// <summary>Ids × 10000 + classes, attributes and pseudo-classes × 100 + types.</summary>
    public int Specificity { get; }

    public static CssSelector? Parse(ReadOnlySpan<char> text)
    {
        text = text.Trim();
        if (text.Length == 0)
            return null;
        var compounds = new List<(CssCompound, char)>();
        var combinator = ' ';
        var i = 0;
        var specificity = 0;
        while (i < text.Length)
        {
            var compound = CssCompound.Parse(text, ref i);
            if (compound is null)
                return null;
            specificity += compound.Specificity;
            compounds.Add((compound, combinator));
            var sawSpace = false;
            while (i < text.Length && SvgScanner.IsSpace(text[i]))
            {
                i++;
                sawSpace = true;
            }

            if (i < text.Length && text[i] == '>')
            {
                combinator = '>';
                i++;
                while (i < text.Length && SvgScanner.IsSpace(text[i]))
                    i++;
            }
            else if (i < text.Length && (text[i] == '+' || text[i] == '~'))
            {
                return null;
            }
            else if (sawSpace)
            {
                combinator = ' ';
            }
            else if (i < text.Length)
            {
                return null;
            }
        }

        // Stored right to left; each compound keeps the combinator written before it, which joins it to the compound on
        // its left, the next one in this list.
        var parts = new List<(CssCompound, char)>(compounds.Count);
        for (var k = compounds.Count - 1; k >= 0; k--)
            parts.Add(compounds[k]);
        return new CssSelector(parts, specificity);
    }

    public bool Matches(SvgElement element) => Matches(element, 0);

    private bool Matches(SvgElement element, int index)
    {
        var (compound, combinator) = _parts[index];
        if (!compound.Matches(element))
            return false;
        if (index + 1 == _parts.Count)
            return true;
        if (combinator == '>')
            return element.Parent is { } parent && Matches(parent, index + 1);
        for (var ancestor = element.Parent; ancestor is not null; ancestor = ancestor.Parent)
        {
            if (Matches(ancestor, index + 1))
                return true;
        }

        return false;
    }
}
