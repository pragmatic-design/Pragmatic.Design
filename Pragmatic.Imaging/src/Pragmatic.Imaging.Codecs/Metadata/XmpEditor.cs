using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     Sets and removes XMP properties, editing the packet as it was written: every property not named, in whatever RDF
///     form, comes out as it went in. <see cref="ToPacket" /> gives the packet to write back.
/// </summary>
/// <remarks>
///     <para>
///         A property is set on the first <c>rdf:Description</c>, as an element, after every occurrence of it is removed,
///         element or attribute, from every description. Its namespace takes the prefix the packet already gives it, else
///         the one <see cref="DeclareNamespace" /> named, else the usual one for the namespaces <see cref="XmpNamespaces" />
///         lists.
///     </para>
///     <para>
///         <see cref="RemoveGps" /> also reaches a JPEG's extended packet, which the editor holds when the file has one and
///         the main packet names it.
///     </para>
/// </remarks>
public sealed class XmpEditor
{
    private const string Wrapper = "W5M0MpCehiHzreSzNTczkc9d";

    private static readonly XNamespace Rdf = XmpNamespaces.Rdf;
    private static readonly XName Description = Rdf + "Description";
    private static readonly XName About = Rdf + "about";
    private static readonly XName Item = Rdf + "li";
    private static readonly XName Lang = XNamespace.Xml + "lang";

    private static readonly Dictionary<string, string> UsualPrefixes = new(StringComparer.Ordinal)
    {
        [XmpNamespaces.DublinCore] = "dc",
        [XmpNamespaces.Basic] = "xmp",
        [XmpNamespaces.Rights] = "xmpRights",
        [XmpNamespaces.MediaManagement] = "xmpMM",
        [XmpNamespaces.Photoshop] = "photoshop",
        [XmpNamespaces.Exif] = "exif",
        [XmpNamespaces.Tiff] = "tiff",
        [XmpNamespaces.Note] = "xmpNote",
    };

    private readonly XDocument _main;
    private readonly Dictionary<string, string> _declared = new(StringComparer.Ordinal);

    /// <summary>An editor over a new, empty packet.</summary>
    public XmpEditor() => _main = Empty();

    /// <summary>An editor over <paramref name="source" />'s packet and, when it has one, its extended packet.</summary>
    public XmpEditor(XmpData source)
    {
        ArgumentNullException.ThrowIfNull(source);
        // The reader that made the source held it to its limits already.
        var limits = MetadataLimits.Default with { MaximumXmpBytes = Math.Max(source.Packet.Length, source.ExtendedPacket.Length) };
        _main = XmpReader.Document(source.Packet, limits);
        if (source.HasExtendedPacket)
            Extended = XmpReader.Document(source.ExtendedPacket, limits);
    }

    /// <summary>The extended packet, when the source had one.</summary>
    internal XDocument? Extended { get; }

    /// <summary>Whether <see cref="RemoveGps" /> changed the extended packet, which then has to be written again.</summary>
    internal bool ExtendedChanged { get; private set; }

    /// <summary>The prefix to give <paramref name="ns" /> where the packet does not declare it already.</summary>
    /// <exception cref="ArgumentException">The prefix is not an XML name.</exception>
    public XmpEditor DeclareNamespace(string prefix, string ns)
    {
        ArgumentException.ThrowIfNullOrEmpty(ns);
        XmlConvert.VerifyNCName(prefix);
        _declared[ns] = prefix;
        return this;
    }

    /// <summary>Sets a simple text property.</summary>
    /// <exception cref="ArgumentException">The namespace has no prefix to write it with (<see cref="DeclareNamespace" />).</exception>
    public XmpEditor SetText(string ns, string name, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        Replace(ns, name, value);
        return this;
    }

    /// <summary>
    ///     Sets one language of a language alternative (<c>rdf:Alt</c>), as <c>dc:title</c> is: the other languages it has
    ///     are kept, and <c>x-default</c> comes first.
    /// </summary>
    /// <exception cref="ArgumentException">The namespace has no prefix to write it with (<see cref="DeclareNamespace" />).</exception>
    public XmpEditor SetAlternative(string ns, string name, string value, string language = "x-default")
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentException.ThrowIfNullOrEmpty(language);
        var existing = Occurrences(_main, ns, name).OfType<XElement>().Select(e => e.Element(Rdf + "Alt")).FirstOrDefault(a => a is not null);
        if (existing is null)
        {
            Replace(ns, name, new XElement(Rdf + "Alt"));
            existing = Occurrences(_main, ns, name).OfType<XElement>().Single().Element(Rdf + "Alt")!;
        }
        else
        {
            // The alternative found stays; any other occurrence of the property goes.
            var keep = existing.Parent!;
            foreach (var other in Occurrences(_main, ns, name).Where(o => o != keep).ToList())
                Detach(other);
        }

        var item = existing.Elements(Item).FirstOrDefault(li => string.Equals(li.Attribute(Lang)?.Value, language, StringComparison.OrdinalIgnoreCase));
        if (item is null)
        {
            item = new XElement(Item, new XAttribute(Lang, language));
            if (language == "x-default")
                existing.AddFirst(item);
            else
                existing.Add(item);
        }

        item.Value = value;
        return this;
    }

    /// <summary>Sets an unordered array (<c>rdf:Bag</c>), as <c>dc:subject</c> is.</summary>
    /// <exception cref="ArgumentException">The namespace has no prefix to write it with (<see cref="DeclareNamespace" />).</exception>
    public XmpEditor SetBag(string ns, string name, IEnumerable<string> items) => SetArray(ns, name, "Bag", items);

    /// <summary>Sets an ordered array (<c>rdf:Seq</c>), as <c>dc:creator</c> is.</summary>
    /// <exception cref="ArgumentException">The namespace has no prefix to write it with (<see cref="DeclareNamespace" />).</exception>
    public XmpEditor SetSeq(string ns, string name, IEnumerable<string> items) => SetArray(ns, name, "Seq", items);

    /// <summary>Removes a property, in whichever form and description it is written; false when there was none.</summary>
    public bool Remove(string ns, string name)
    {
        var found = Occurrences(_main, ns, name).ToList();
        found.ForEach(Detach);
        return found.Count > 0;
    }

    /// <summary>
    ///     Removes every property and structure field, at any depth, whose name starts with <c>GPS</c> in any case: the EXIF
    ///     namespace's position, the IPTC Extension's location fields, a drone's <c>GpsLatitude</c>. Returns how many went.
    /// </summary>
    public int RemoveGps()
    {
        var removed = RemovePositions(_main);
        if (Extended is not null && RemovePositions(Extended) is var extended and > 0)
        {
            ExtendedChanged = true;
            removed += extended;
        }

        return removed;
    }

    /// <summary>The packet as UTF-8, wrapped in its <c>xpacket</c> instructions.</summary>
    public byte[] ToPacket() => Serialize(_main);

    internal static byte[] Serialize(XDocument document)
    {
        var settings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            OmitXmlDeclaration = document.Declaration is null,
            NewLineHandling = NewLineHandling.None,
        };
        using var output = new MemoryStream();
        using (var writer = XmlWriter.Create(output, settings))
            document.Save(writer);
        return output.ToArray();
    }

    private static XDocument Empty() => new(
        new XProcessingInstruction("xpacket", $"begin=\"{(char)0xFEFF}\" id=\"{Wrapper}\""),
        new XElement(XName.Get("xmpmeta", XmpNamespaces.Meta), new XAttribute(XNamespace.Xmlns + "x", XmpNamespaces.Meta),
            new XElement(Rdf + "RDF", new XAttribute(XNamespace.Xmlns + "rdf", XmpNamespaces.Rdf),
                new XElement(Description, new XAttribute(About, "")))),
        new XProcessingInstruction("xpacket", "end=\"w\""));

    private XmpEditor SetArray(string ns, string name, string kind, IEnumerable<string> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        Replace(ns, name, new XElement(Rdf + kind, items.Select(i => new XElement(Item, i ?? throw new ArgumentException("An item is null.", nameof(items))))));
        return this;
    }

    private void Replace(string ns, string name, object content)
    {
        ArgumentException.ThrowIfNullOrEmpty(ns);
        XmlConvert.VerifyNCName(name);
        var description = FirstDescription();
        var prefix = PrefixFor(description, ns);
        Remove(ns, name);
        if (description.GetPrefixOfNamespace(ns) is null)
            description.Add(new XAttribute(XNamespace.Xmlns + prefix, ns));
        description.Add(new XElement(XName.Get(name, ns), content));
    }

    private XElement FirstDescription()
    {
        var rdf = _main.Descendants(Rdf + "RDF").FirstOrDefault()
                  ?? throw new MetadataException("The XMP packet has no rdf:RDF element to hold properties.", MetadataError.Malformed);
        if (rdf.Element(Description) is { } first)
            return first;
        var description = new XElement(Description, new XAttribute(About, ""));
        rdf.Add(description);
        return description;
    }

    private string PrefixFor(XElement description, string ns)
    {
        if (description.GetPrefixOfNamespace(ns) is { } inScope)
            return inScope;
        var prefix = _declared.GetValueOrDefault(ns)
                     ?? _main.Descendants().Attributes().FirstOrDefault(a => a.IsNamespaceDeclaration && a.Value == ns)?.Name.LocalName
                     ?? UsualPrefixes.GetValueOrDefault(ns)
                     ?? throw new ArgumentException($"No prefix is known for the namespace {ns}: name one with DeclareNamespace.", nameof(ns));
        if (description.GetNamespaceOfPrefix(prefix) is { } taken && taken.NamespaceName != ns)
            throw new ArgumentException($"The prefix {prefix} already names {taken.NamespaceName} in this packet.", nameof(ns));
        return prefix;
    }

    // A property of a description: an attribute (the shorthand) or a child element.
    private static IEnumerable<XObject> Occurrences(XDocument document, string ns, string name)
    {
        var xname = XName.Get(name, ns);
        foreach (var description in document.Descendants(Description))
        {
            if (description.Attribute(xname) is { } attribute)
                yield return attribute;
            foreach (var element in description.Elements(xname))
                yield return element;
        }
    }

    private static int RemovePositions(XDocument document)
    {
        var attributes = document.Descendants().Attributes().Where(a => !a.IsNamespaceDeclaration && IsGps(a.Name)).ToList();
        var elements = document.Descendants().Where(e => IsGps(e.Name)).ToList();
        attributes.ForEach(Detach);
        // An element inside one removed goes with it.
        elements.Where(e => !e.Ancestors().Any(a => IsGps(a.Name))).ToList().ForEach(Detach);
        return attributes.Count + elements.Count;
    }

    private static bool IsGps(XName name) =>
        name.Namespace != Rdf && name.Namespace != XNamespace.Xml && name.Namespace != XNamespace.None
        && name.LocalName.StartsWith("GPS", StringComparison.OrdinalIgnoreCase);

    // An element goes with the white space that indented it, so the packet reads as if it had never been there.
    private static void Detach(XObject node)
    {
        switch (node)
        {
            case XAttribute attribute:
                attribute.Remove();
                break;
            case XElement element:
                if (element.PreviousNode is XText text && string.IsNullOrWhiteSpace(text.Value))
                    text.Remove();
                element.Remove();
                break;
        }
    }
}
