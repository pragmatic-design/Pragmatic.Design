using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     Reads XMP: the packet's RDF (XMP Specification Part 1, §7) as properties, simple values, structures and arrays,
///     whether written as elements or in the attribute shorthand.
/// </summary>
/// <remarks>
///     <para>
///         The packet is parsed with DTDs prohibited and no resolver, so it can name no entity and fetch nothing, and is
///         bounded by <see cref="MetadataLimits.MaximumXmpBytes" /> and <see cref="MetadataLimits.MaximumXmpDepth" />. Text
///         that is not valid UTF-8 is read with the replacement character, as ExifTool reads it; XML that does not parse is
///         refused.
///     </para>
///     <para>
///         An empty property element naming a node with <c>rdf:nodeID</c>, as some writers point at an array, takes that
///         node's value. A node shared between properties, which RDF allows and XMP does not, is not merged into them.
///     </para>
/// </remarks>
public static class XmpReader
{
    private static readonly XName About = XName.Get("about", XmpNamespaces.Rdf);
    private static readonly XName Resource = XName.Get("resource", XmpNamespaces.Rdf);
    private static readonly XName ParseType = XName.Get("parseType", XmpNamespaces.Rdf);
    private static readonly XName NodeId = XName.Get("nodeID", XmpNamespaces.Rdf);
    private static readonly XName Rdf = XName.Get("RDF", XmpNamespaces.Rdf);
    private static readonly XName Description = XName.Get("Description", XmpNamespaces.Rdf);
    private static readonly XName Item = XName.Get("li", XmpNamespaces.Rdf);
    private static readonly XName Value = XName.Get("value", XmpNamespaces.Rdf);
    private static readonly XName Lang = XName.Get("lang", XmpNamespaces.Xml);
    private static readonly XName Toolkit = XName.Get("xmptk", XmpNamespaces.Meta);

    /// <summary>
    ///     The XMP of an image file: a JPEG's APP1 packet with its extension, a PNG's <c>iTXt</c>, a WebP's <c>XMP </c> chunk,
    ///     a TIFF's tag 700, an AVIF's <c>application/rdf+xml</c> item. Null when the file carries none.
    /// </summary>
    /// <exception cref="MetadataException">The packet is over <paramref name="limits" />, nests too deep, or is not XML.</exception>
    /// <exception cref="ImageDecodeException">The file is an AVIF whose container is too damaged to find the item in.</exception>
    public static XmpData? FromImage(ReadOnlySpan<byte> file, MetadataLimits? limits = null)
    {
        limits ??= MetadataLimits.Default;
        var (main, extended) = EmbeddedXmp.Find(file, limits);
        if (main is null || ReadOrDamaged(main, limits) is not { } data)
            return null;
        if (data.Find(XmpNamespaces.Note, "HasExtendedXMP")?.Text is not { Length: 32 } guid
            || EmbeddedXmp.Assemble(extended, guid, limits) is not { } packet
            || ReadOrDamaged(packet, limits) is not { } extension)
            return data;

        return new XmpData(main, packet, data.Toolkit, data.About, [.. data.Properties, .. extension.Properties]);
    }

    // A packet in an image that is not well-formed is damaged, as an EXIF block pointing past its end is: it is left out
    // and the rest of the file read. One that is hostile, over a limit or declaring a DTD, still refuses the file.
    private static XmpData? ReadOrDamaged(byte[] packet, MetadataLimits limits)
    {
        try
        {
            return Read(packet, limits);
        }
        catch (MetadataException e) when (e.Reason == MetadataError.Malformed)
        {
            return null;
        }
    }

    /// <summary>An XMP packet as stored: a sidecar file's bytes, or a block taken from a container.</summary>
    /// <exception cref="MetadataException">The packet is over <paramref name="limits" />, nests too deep, or is not XML.</exception>
    public static XmpData Read(ReadOnlySpan<byte> packet, MetadataLimits? limits = null)
    {
        limits ??= MetadataLimits.Default;
        var document = Document(packet, limits);
        var rdf = document.Descendants(Rdf).FirstOrDefault();
        var nodes = new Dictionary<string, XElement>(StringComparer.Ordinal);
        foreach (var node in rdf?.Elements() ?? [])
        {
            if (node.Attribute(NodeId)?.Value is { } id)
                nodes.TryAdd(id, node);
        }

        var scope = new Scope(limits, nodes);
        string? about = null;
        var properties = new List<XmpProperty>();
        foreach (var description in rdf?.Elements(Description) ?? [])
        {
            // Early packets write about unqualified, as RDF once allowed.
            if (string.IsNullOrEmpty(about))
                about = (description.Attribute(About) ?? description.Attribute("about"))?.Value;
            properties.AddRange(Fields(description, 1, scope));
        }

        return new XmpData(packet.ToArray(), null, document.Root?.Attribute(Toolkit)?.Value, about, properties);
    }

    /// <summary>
    ///     The packet as XML, decoded and parsed under the same rules as <see cref="Read" />, white space kept; the depth is
    ///     not checked here.
    /// </summary>
    internal static XDocument Document(ReadOnlySpan<byte> packet, MetadataLimits limits)
    {
        if (packet.Length > limits.MaximumXmpBytes)
            throw new MetadataException($"The XMP packet is {packet.Length} bytes; the limit is {limits.MaximumXmpBytes}.", MetadataError.TooLarge);
        return Parse(Decode(packet), limits);
    }

    // UTF-16 and UTF-32 by their byte order mark, or without one by how the first '<' is spelt (XML 1.0, Appendix F), else
    // UTF-8, with invalid bytes replaced rather than refused.
    private static string Decode(ReadOnlySpan<byte> packet)
    {
        Encoding encoding = packet switch
        {
            [0xFF, 0xFE, 0, 0, ..] or [(byte)'<', 0, 0, 0, ..] => Encoding.UTF32,
            [0, 0, 0xFE, 0xFF, ..] or [0, 0, 0, (byte)'<', ..] => new UTF32Encoding(bigEndian: true, byteOrderMark: true),
            [0xFF, 0xFE, ..] or [(byte)'<', 0, ..] => Encoding.Unicode,
            [0xFE, 0xFF, ..] or [0, (byte)'<', ..] => Encoding.BigEndianUnicode,
            _ => Encoding.UTF8,
        };
        var preamble = encoding.Preamble;
        if (packet.StartsWith(preamble))
            packet = packet[preamble.Length..];
        return encoding.GetString(packet);
    }

    private static XDocument Parse(string text, MetadataLimits limits)
    {
        // What follows the packet's end, and what precedes its first element, is padding a writer may leave: NULs, spaces.
        var start = text.IndexOf('<');
        var end = text.LastIndexOf('>');
        if (start < 0 || end < start)
            throw new MetadataException("The XMP packet holds no XML.", MetadataError.Malformed);
        if (DeclaresDtd(text.AsSpan(start)))
            throw new MetadataException("The XMP packet declares a DTD.", MetadataError.Prohibited);
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = limits.MaximumXmpBytes,
            MaxCharactersFromEntities = 0,
        };
        try
        {
            using var reader = XmlReader.Create(new StringReader(WithoutControlCharacters(text[start..(end + 1)])), settings);
            // The reader reports white space, so the document keeps it: an edit leaves the rest of the packet as it was.
            return XDocument.Load(reader, LoadOptions.PreserveWhitespace);
        }
        catch (XmlException e)
        {
            throw new MetadataException($"The XMP packet is not well-formed XML: {e.Message}", MetadataError.Malformed);
        }
    }

    // A DOCTYPE can only come in the prolog: after the declaration, processing instructions, comments and white space, and
    // before the first element. The parser prohibits it too; this tells it apart from a packet that is merely broken.
    private static bool DeclaresDtd(ReadOnlySpan<char> xml)
    {
        while (true)
        {
            xml = xml.TrimStart();
            if (xml.StartsWith("<?", StringComparison.Ordinal))
                xml = Skip(xml, "?>");
            else if (xml.StartsWith("<!--", StringComparison.Ordinal))
                xml = Skip(xml, "-->");
            else
                return xml.StartsWith("<!DOCTYPE", StringComparison.Ordinal);
        }

        static ReadOnlySpan<char> Skip(ReadOnlySpan<char> xml, string end) =>
            xml.IndexOf(end, StringComparison.Ordinal) is var at and >= 0 ? xml[(at + end.Length)..] : [];
    }

    // Writers put control characters where XML allows none, as an xpacket's begin attribute meant to hold a byte order mark
    // holding 0x1A; ExifTool reads past them. Each becomes the replacement character, so the rest parses.
    private static string WithoutControlCharacters(string xml)
    {
        if (!xml.Any(IsControl))
            return xml;
        return string.Create(xml.Length, xml, (span, source) =>
        {
            for (var i = 0; i < source.Length; i++)
                span[i] = IsControl(source[i]) ? (char)0xFFFD : source[i];
        });
    }

    private static bool IsControl(char c) => c < ' ' && c is not ('\t' or '\n' or '\r');

    // The properties of a description or a structure: its attributes (the shorthand) and its child elements.
    private static List<XmpProperty> Fields(XElement owner, int depth, Scope scope)
    {
        scope.Check(depth);
        var fields = new List<XmpProperty>();
        foreach (var attribute in owner.Attributes())
        {
            if (IsProperty(attribute.Name))
                fields.Add(new XmpProperty(attribute.Name.NamespaceName, Prefix(owner, attribute.Name), attribute.Name.LocalName,
                    XmpPropertyKind.Simple, attribute.Value, null, []));
        }

        // An element of the RDF syntax itself (rdf:type, rdf:value) states something about the node, and is not a field.
        foreach (var element in owner.Elements().Where(e => e.Name.Namespace != XmpNamespaces.Rdf))
            fields.Add(Property(element, depth, scope));
        return fields;
    }

    private static XmpProperty Property(XElement element, int depth, Scope scope)
    {
        var name = new Name(element.Name.NamespaceName, Prefix(element, element.Name), element.Name.LocalName, element.Attribute(Lang)?.Value);

        if (element.Attribute(Resource) is { } resource)
            return name.Simple(resource.Value);
        if (element.Attribute(ParseType)?.Value == "Resource")
            return Structure(name, element, depth, scope);

        var children = element.Elements().ToList();
        if (children.Count == 0 && element.Attribute(NodeId)?.Value is { } id && scope.Nodes.TryGetValue(id, out var node)
            && !element.Attributes().Any(a => IsProperty(a.Name)))
            children = [node];

        if (children is [var only])
        {
            if (only.Name.Namespace == XmpNamespaces.Rdf && only.Name.LocalName is "Bag" or "Seq" or "Alt")
                return Array(name, only, depth, scope);
            if (only.Name == Description)
                return Structure(name, only, depth, scope);
        }

        if (children.Count > 0 || element.Attributes().Any(a => IsProperty(a.Name)))
            return Structure(name, element, depth, scope);
        return name.Simple(element.Value);
    }

    private static XmpProperty Array(Name name, XElement container, int depth, Scope scope)
    {
        scope.Check(depth + 1);
        var kind = container.Name.LocalName switch { "Bag" => XmpPropertyKind.Bag, "Seq" => XmpPropertyKind.Seq, _ => XmpPropertyKind.Alt };
        var items = container.Elements(Item).Select(li => Property(li, depth + 1, scope)).ToList();
        return new XmpProperty(name.Namespace, name.Prefix, name.Local, kind, null, name.Language, items);
    }

    // A structure, or a value with qualifiers (rdf:value), whose fields are the owner's attributes and child elements.
    private static XmpProperty Structure(Name name, XElement owner, int depth, Scope scope)
    {
        if (owner.Element(Value) is { } value)
            return (name with { Language = name.Language ?? value.Attribute(Lang)?.Value }).Simple(value.Value);
        return new XmpProperty(name.Namespace, name.Prefix, name.Local, XmpPropertyKind.Struct, null, name.Language, Fields(owner, depth + 1, scope));
    }

    // Attributes that are properties: not the RDF syntax's, not xml:lang, not namespace declarations.
    private static bool IsProperty(XName name) =>
        name.Namespace != XNamespace.Xmlns && name.Namespace != XmpNamespaces.Rdf && name.Namespace != XmpNamespaces.Xml
        && name.Namespace != XNamespace.None && name.Namespace != XmpNamespaces.Meta;

    private static string Prefix(XElement scope, XName name) => scope.GetPrefixOfNamespace(name.Namespace) ?? "";

    private readonly record struct Name(string Namespace, string Prefix, string Local, string? Language)
    {
        public XmpProperty Simple(string value) => new(Namespace, Prefix, Local, XmpPropertyKind.Simple, value, Language, []);
    }

    // The limits, and the packet's nodes by rdf:nodeID. A node referring to itself nests until the depth limit stops it.
    private sealed record Scope(MetadataLimits Limits, Dictionary<string, XElement> Nodes)
    {
        public void Check(int depth)
        {
            if (depth > Limits.MaximumXmpDepth)
                throw new MetadataException($"XMP structures nest deeper than {Limits.MaximumXmpDepth} levels.", MetadataError.TooDeep);
        }
    }
}
