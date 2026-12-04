using Pragmatic.Imaging.Codecs.Svg.Css;

namespace Pragmatic.Imaging.Codecs.Svg;

/// <summary>
///     Settles each element's specified properties as CSS orders them: a presentation attribute lowest, then the style
///     sheets' rules by specificity and order, then the <c>style</c> attribute; a declaration marked <c>!important</c>
///     above every one that is not. Only properties are taken from CSS: a geometry attribute such as <c>width</c> in a
///     rule is ignored.
/// </summary>
internal static class SvgCascade
{
    /// <summary>The properties SVG lets an attribute, a rule or a style set.</summary>
    public static readonly HashSet<string> Properties = new(StringComparer.Ordinal)
    {
        "alignment-baseline", "baseline-shift", "clip", "clip-path", "clip-rule", "color", "color-interpolation",
        "color-interpolation-filters", "color-rendering", "direction", "display", "dominant-baseline", "fill",
        "fill-opacity", "fill-rule", "filter", "flood-color", "flood-opacity", "font", "font-family", "font-kerning",
        "font-size", "font-size-adjust", "font-stretch", "font-style", "font-variant", "font-weight",
        "glyph-orientation-horizontal", "glyph-orientation-vertical", "image-rendering", "isolation", "letter-spacing",
        "lighting-color", "marker", "marker-end", "marker-mid", "marker-start", "mask", "mask-type", "mix-blend-mode", "opacity",
        "overflow", "paint-order", "pointer-events", "shape-rendering", "stop-color", "stop-opacity", "stroke",
        "stroke-dasharray", "stroke-dashoffset", "stroke-linecap", "stroke-linejoin", "stroke-miterlimit",
        "stroke-opacity", "stroke-width", "text-anchor", "text-decoration", "text-rendering", "transform",
        "transform-origin", "unicode-bidi", "visibility", "word-spacing", "writing-mode",
    };

    // Properties CSS sets and SVG gives no presentation attribute for: an attribute of that name is not one.
    private static readonly HashSet<string> CssOnly = new(StringComparer.Ordinal) { "font-kerning" };

    public static void Apply(SvgElement root, List<string> sheets)
    {
        var sheet = new CssStyleSheet();
        foreach (var text in sheets)
            sheet.Add(text);
        Apply(root, sheet.Rules);
    }

    private static void Apply(SvgElement element, List<CssRule> rules)
    {
        // Each candidate's rank: important first, then style attribute over rules over attributes, then specificity, then order.
        var ranks = new Dictionary<string, (bool Important, int Origin, int Specificity, int Order)>(StringComparer.Ordinal);
        foreach (var (name, value) in element.Attributes)
        {
            if (Properties.Contains(name) && !CssOnly.Contains(name))
                Set(element, ranks, name, value.Trim(), (false, 0, 0, 0));
        }

        foreach (var rule in rules)
        {
            if (!rule.Selector.Matches(element))
                continue;
            foreach (var declaration in rule.Declarations)
                Declare(element, ranks, declaration, 1, rule.Selector.Specificity, rule.Order);
        }

        if (element.Attribute("style") is { } style)
        {
            foreach (var declaration in CssDeclaration.ParseBlock(CssStyleSheet.StripComments(style)))
                Declare(element, ranks, declaration, 2, 0, 0);
        }

        foreach (var child in element.Children)
            Apply(child, rules);
    }

    private static void Declare(SvgElement element, Dictionary<string, (bool, int, int, int)> ranks, CssDeclaration declaration,
        int origin, int specificity, int order)
    {
        if (declaration.Name == "marker")
        {
            // The shorthand sets the three markers.
            foreach (var name in (string[])["marker-start", "marker-mid", "marker-end"])
                Set(element, ranks, name, declaration.Value, (declaration.Important, origin, specificity, order));
            return;
        }

        if (Properties.Contains(declaration.Name))
            Set(element, ranks, declaration.Name, declaration.Value, (declaration.Important, origin, specificity, order));
    }

    private static void Set(SvgElement element, Dictionary<string, (bool, int, int, int)> ranks, string name, string value,
        (bool Important, int Origin, int Specificity, int Order) rank)
    {
        if (ranks.TryGetValue(name, out var held) && Compare(rank, held) < 0)
            return;
        ranks[name] = rank;
        element.Specified[name] = value;
    }

    private static int Compare((bool Important, int Origin, int Specificity, int Order) a, (bool Important, int Origin, int Specificity, int Order) b)
    {
        if (a.Important != b.Important)
            return a.Important ? 1 : -1;
        if (a.Origin != b.Origin)
            return a.Origin.CompareTo(b.Origin);
        if (a.Specificity != b.Specificity)
            return a.Specificity.CompareTo(b.Specificity);
        return a.Order.CompareTo(b.Order);
    }
}
