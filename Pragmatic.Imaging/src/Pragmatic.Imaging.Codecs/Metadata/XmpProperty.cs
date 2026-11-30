namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     One XMP property, an array item or a structure's field: its namespace and name, and its value, a text, the items of
///     an array, or the fields of a structure.
/// </summary>
public sealed class XmpProperty
{
    internal XmpProperty(string ns, string prefix, string name, XmpPropertyKind kind, string? value, string? language,
        IReadOnlyList<XmpProperty> children)
    {
        Namespace = ns;
        Prefix = prefix;
        Name = name;
        Kind = kind;
        Value = value;
        Language = language;
        Children = children;
    }

    /// <summary>The namespace URI, as <c>http://purl.org/dc/elements/1.1/</c>.</summary>
    public string Namespace { get; }

    /// <summary>The prefix the packet binds the namespace to, as <c>dc</c>; only the namespace identifies it.</summary>
    public string Prefix { get; }

    /// <summary>The local name, as <c>creator</c>; <c>li</c> for an array item.</summary>
    public string Name { get; }

    public XmpPropertyKind Kind { get; }

    /// <summary>A simple value's text, or a URI given as <c>rdf:resource</c>; null for an array or a structure.</summary>
    public string? Value { get; }

    /// <summary>The <c>xml:lang</c> qualifier, as a language alternative's items carry it; null when there is none.</summary>
    public string? Language { get; }

    /// <summary>An array's items, in order, or a structure's fields; empty for a simple value.</summary>
    public IReadOnlyList<XmpProperty> Children { get; }

    /// <summary>
    ///     The value in the default language: a simple value's text, or a language alternative's <c>x-default</c> item, else
    ///     its first. Null for anything else.
    /// </summary>
    public string? Text => Kind switch
    {
        XmpPropertyKind.Simple => Value,
        XmpPropertyKind.Alt => (Children.FirstOrDefault(c => c.Language == "x-default") ?? (Children.Count > 0 ? Children[0] : null))?.Value,
        _ => null,
    };

    /// <summary>An array's simple items as text, in order; a simple value as one item.</summary>
    public IReadOnlyList<string> Texts => Kind switch
    {
        XmpPropertyKind.Simple => Value is null ? [] : [Value],
        XmpPropertyKind.Bag or XmpPropertyKind.Seq or XmpPropertyKind.Alt => [.. Children.Where(c => c.Value is not null).Select(c => c.Value!)],
        _ => [],
    };

    /// <summary>A structure's field, or null.</summary>
    public XmpProperty? Field(string ns, string name) =>
        Kind == XmpPropertyKind.Struct ? Children.FirstOrDefault(c => c.Namespace == ns && c.Name == name) : null;
}
