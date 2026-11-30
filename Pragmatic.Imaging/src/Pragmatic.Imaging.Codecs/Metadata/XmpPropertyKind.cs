namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>The forms an XMP value takes (XMP Specification Part 1, §6.2).</summary>
public enum XmpPropertyKind
{
    /// <summary>A text value, or a URI.</summary>
    Simple,

    /// <summary>A structure: named fields, each a property.</summary>
    Struct,

    /// <summary>An unordered array (<c>rdf:Bag</c>).</summary>
    Bag,

    /// <summary>An ordered array (<c>rdf:Seq</c>).</summary>
    Seq,

    /// <summary>Alternatives (<c>rdf:Alt</c>): a language alternative when its items carry <c>xml:lang</c>.</summary>
    Alt,
}
