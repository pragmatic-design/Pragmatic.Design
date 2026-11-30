namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     An image's XMP: the packet as stored, every property as <see cref="Properties" />, and the common ones typed. The
///     properties of an extended packet (a JPEG's, across APP1 segments) follow the main packet's.
/// </summary>
public sealed class XmpData
{
    private readonly byte[] _packet;
    private readonly byte[]? _extendedPacket;

    internal XmpData(byte[] packet, byte[]? extendedPacket, string? toolkit, string? about, IReadOnlyList<XmpProperty> properties)
    {
        _packet = packet;
        _extendedPacket = extendedPacket;
        Toolkit = toolkit;
        About = about;
        Properties = properties;
    }

    /// <summary>The main packet's bytes, as stored, its padding included.</summary>
    public ReadOnlySpan<byte> Packet => _packet;

    /// <summary>The extended packet's bytes, reassembled from a JPEG's segments; empty when there is none.</summary>
    public ReadOnlySpan<byte> ExtendedPacket => _extendedPacket;

    /// <summary>Whether the properties include an extended packet's.</summary>
    public bool HasExtendedPacket => _extendedPacket is not null;

    /// <summary>The tool that wrote the packet (<c>x:xmptk</c>), or null.</summary>
    public string? Toolkit { get; }

    /// <summary>The resource the properties describe (<c>rdf:about</c>), usually empty; null when no description says.</summary>
    public string? About { get; }

    /// <summary>Every top-level property, in the order the packet lists them.</summary>
    public IReadOnlyList<XmpProperty> Properties { get; }

    /// <summary>The first property of <paramref name="name" /> in <paramref name="ns" />, or null.</summary>
    public XmpProperty? Find(string ns, string name) => Properties.FirstOrDefault(p => p.Namespace == ns && p.Name == name);

    /// <summary>The title (dc:title), in the default language.</summary>
    public string? Title => Find(XmpNamespaces.DublinCore, "title")?.Text;

    /// <summary>The description or caption (dc:description), in the default language.</summary>
    public string? Description => Find(XmpNamespaces.DublinCore, "description")?.Text;

    /// <summary>The copyright notice (dc:rights), in the default language.</summary>
    public string? Rights => Find(XmpNamespaces.DublinCore, "rights")?.Text;

    /// <summary>The creators, in order (dc:creator).</summary>
    public IReadOnlyList<string> Creators => Find(XmpNamespaces.DublinCore, "creator")?.Texts ?? [];

    /// <summary>The keywords (dc:subject).</summary>
    public IReadOnlyList<string> Keywords => Find(XmpNamespaces.DublinCore, "subject")?.Texts ?? [];

    /// <summary>When the resource was created (xmp:CreateDate), as the packet writes it: ISO 8601, possibly partial.</summary>
    public string? CreateDate => Find(XmpNamespaces.Basic, "CreateDate")?.Text;

    /// <summary>When it was last modified (xmp:ModifyDate), as the packet writes it.</summary>
    public string? ModifyDate => Find(XmpNamespaces.Basic, "ModifyDate")?.Text;

    /// <summary>The application that made it (xmp:CreatorTool).</summary>
    public string? CreatorTool => Find(XmpNamespaces.Basic, "CreatorTool")?.Text;

    /// <summary>The rating (xmp:Rating), -1 (rejected) to 5.</summary>
    public double? Rating =>
        double.TryParse(Find(XmpNamespaces.Basic, "Rating")?.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var rating)
            ? rating
            : null;

    /// <summary>The label (xmp:Label).</summary>
    public string? Label => Find(XmpNamespaces.Basic, "Label")?.Text;

    /// <summary>The headline (photoshop:Headline).</summary>
    public string? Headline => Find(XmpNamespaces.Photoshop, "Headline")?.Text;

    /// <summary>The city shown (photoshop:City).</summary>
    public string? City => Find(XmpNamespaces.Photoshop, "City")?.Text;

    /// <summary>The province or state shown (photoshop:State).</summary>
    public string? State => Find(XmpNamespaces.Photoshop, "State")?.Text;

    /// <summary>The country shown (photoshop:Country).</summary>
    public string? Country => Find(XmpNamespaces.Photoshop, "Country")?.Text;

    /// <summary>Who to credit (photoshop:Credit).</summary>
    public string? Credit => Find(XmpNamespaces.Photoshop, "Credit")?.Text;
}
