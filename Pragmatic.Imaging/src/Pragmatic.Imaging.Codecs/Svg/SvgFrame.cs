namespace Pragmatic.Imaging.Codecs.Svg;

/// <summary>
///     An element as it is being rendered, with the frame it inherits from: its parent in the document, or the
///     <c>use</c> that drew it, which is where SVG says a referenced element inherits from.
/// </summary>
internal sealed class SvgFrame(SvgElement element, SvgFrame? parent)
{
    private static readonly HashSet<string> Inherited = new(StringComparer.Ordinal)
    {
        "clip-rule", "color", "color-interpolation", "color-interpolation-filters", "color-rendering", "direction",
        "dominant-baseline", "fill", "fill-opacity", "fill-rule", "font", "font-family", "font-kerning", "font-size",
        "font-size-adjust", "font-stretch", "font-style", "font-variant", "font-weight", "glyph-orientation-horizontal",
        "glyph-orientation-vertical", "image-rendering", "letter-spacing", "marker-end", "marker-mid", "marker-start",
        "paint-order", "pointer-events", "shape-rendering", "stroke", "stroke-dasharray", "stroke-dashoffset",
        "stroke-linecap", "stroke-linejoin", "stroke-miterlimit", "stroke-opacity", "stroke-width", "text-anchor",
        "text-rendering", "visibility", "word-spacing", "writing-mode",
    };

    private float? _fontSize;

    public SvgElement Element { get; } = element;

    public SvgFrame? Parent { get; } = parent;

    public string? Attribute(string name) => Element.Attribute(name);

    /// <summary>
    ///     The property's value for this element: its own specified value, or, when it has none and the property is
    ///     inherited, or when it says <c>inherit</c>, its parent frame's; null when nothing in the chain sets it.
    /// </summary>
    public string? Value(string name)
    {
        for (var frame = this; frame is not null; frame = frame.Parent)
        {
            if (frame.Element.Specified.TryGetValue(name, out var value))
            {
                if (value.Equals("inherit", StringComparison.OrdinalIgnoreCase))
                    continue;
                return value;
            }

            if (!Inherited.Contains(name))
                return null;
        }

        return null;
    }

    /// <summary>The root element's font size, which <c>rem</c> is.</summary>
    public float RootFontSize => Parent?.RootFontSize ?? FontSize;

    /// <summary>The computed font size in user units: 16 by default, an <c>em</c> or a percentage of the parent's.</summary>
    public float FontSize => _fontSize ??= ComputeFontSize();

    private float ComputeFontSize()
    {
        var parentSize = Parent?.FontSize ?? 16f;
        if (!Element.Specified.TryGetValue("font-size", out var text))
            return parentSize;
        text = text.Trim();
        var keyword = text.ToLowerInvariant() switch
        {
            "xx-small" => 9f, "x-small" => 10f, "small" => 13f, "medium" => 16f, "large" => 18f, "x-large" => 24f,
            "xx-large" => 32f, "larger" => parentSize * 1.2f, "smaller" => parentSize / 1.2f, "inherit" => parentSize,
            _ => (float?)null,
        };
        if (keyword is { } size)
            return size;
        return SvgLength.Parse(text) is { } length && length.Value >= 0 ? length.Resolve(parentSize, parentSize, Parent?.RootFontSize ?? 16) : parentSize;
    }
}
