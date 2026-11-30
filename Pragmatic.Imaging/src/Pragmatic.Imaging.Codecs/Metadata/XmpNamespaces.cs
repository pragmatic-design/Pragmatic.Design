namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>The URIs of the XMP namespaces <see cref="XmpData" /> types.</summary>
public static class XmpNamespaces
{
    /// <summary>Dublin Core: title, description, creator, rights, subject.</summary>
    public const string DublinCore = "http://purl.org/dc/elements/1.1/";

    /// <summary>XMP Basic: create and modify dates, creator tool, rating, label.</summary>
    public const string Basic = "http://ns.adobe.com/xap/1.0/";

    /// <summary>XMP Rights Management.</summary>
    public const string Rights = "http://ns.adobe.com/xap/1.0/rights/";

    /// <summary>XMP Media Management.</summary>
    public const string MediaManagement = "http://ns.adobe.com/xap/1.0/mm/";

    /// <summary>Photoshop: headline, city, state, country, credit.</summary>
    public const string Photoshop = "http://ns.adobe.com/photoshop/1.0/";

    /// <summary>EXIF properties in XMP.</summary>
    public const string Exif = "http://ns.adobe.com/exif/1.0/";

    /// <summary>TIFF properties in XMP.</summary>
    public const string Tiff = "http://ns.adobe.com/tiff/1.0/";

    /// <summary>The XMP note namespace, which names the extended packet (<c>HasExtendedXMP</c>).</summary>
    public const string Note = "http://ns.adobe.com/xmp/note/";

    internal const string Rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";

    internal const string Meta = "adobe:ns:meta/";

    internal const string Xml = "http://www.w3.org/XML/1998/namespace";
}
