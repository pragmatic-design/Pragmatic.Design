namespace Pragmatic.Imaging.Codecs.Svg;

/// <summary>
///     One element of an SVG document as it was read: its local name, its attributes by local name (an <c>xlink:href</c>
///     is <c>href</c>), its children in order, and, for text, the characters inside it. The properties the cascade
///     settled on are filled in once the style sheets are read.
/// </summary>
internal sealed class SvgElement(string name, SvgElement? parent)
{
    public string Name { get; } = name;

    public SvgElement? Parent { get; } = parent;

    public Dictionary<string, string> Attributes { get; } = new(StringComparer.Ordinal);

    public List<SvgElement> Children { get; } = [];

    /// <summary>The text nodes inside a text element, in order, each with the element it belongs to: this one, or a child.</summary>
    public List<SvgTextChunk> Text { get; } = [];

    /// <summary>The properties as the cascade specified them for this element alone: presentation attributes, then rules, then <c>style</c>.</summary>
    public Dictionary<string, string> Specified { get; } = new(StringComparer.Ordinal);

    public string? Id => Attributes.GetValueOrDefault("id");

    public string? Attribute(string name) => Attributes.GetValueOrDefault(name);

    /// <summary>The element's classes, from its <c>class</c> attribute.</summary>
    public IEnumerable<string> Classes =>
        Attributes.TryGetValue("class", out var classes)
            ? classes.Split([' ', '\t', '\n', '\r', '\f'], StringSplitOptions.RemoveEmptyEntries)
            : [];

    /// <summary>The child elements' index of this one among its parent's, for <c>:first-child</c>.</summary>
    public int Index => Parent is null ? 0 : Parent.Children.IndexOf(this);

    public override string ToString() => Id is null ? Name : $"{Name}#{Id}";
}
