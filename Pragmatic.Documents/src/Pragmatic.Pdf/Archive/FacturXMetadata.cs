using System.Text;
using System.Xml;

namespace Pragmatic.Pdf.Archive;

/// <summary>
///     What Factur-X 1.0 (and ZUGFeRD 2, the same specification) asks of the PDF around an invoice: the attached XML's name and
///     relationship, the guideline identifier its profile declares, and the <c>fx</c> XMP schema with the PDF/A extension
///     schema that describes it.
/// </summary>
internal static class FacturXMetadata
{
    public const string Namespace = "urn:factur-x:pdfa:CrossIndustryDocument:invoice:1p0#";

    private const string Ram = "urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100";

    /// <summary>The name the XML is attached under: <c>factur-x.xml</c>, or <c>xrechnung.xml</c> for XRechnung.</summary>
    public static string FileName(PdfFacturXProfile profile) => profile == PdfFacturXProfile.XRechnung ? "xrechnung.xml" : "factur-x.xml";

    /// <summary>The value of <c>fx:ConformanceLevel</c>.</summary>
    public static string Level(PdfFacturXProfile profile) => profile switch
    {
        PdfFacturXProfile.Minimum => "MINIMUM",
        PdfFacturXProfile.BasicWL => "BASIC WL",
        PdfFacturXProfile.Basic => "BASIC",
        PdfFacturXProfile.EN16931 => "EN 16931",
        PdfFacturXProfile.Extended => "EXTENDED",
        PdfFacturXProfile.XRechnung => "XRECHNUNG",
        _ => throw new ArgumentOutOfRangeException(nameof(profile), profile, "Not a Factur-X profile."),
    };

    /// <summary>The relationship the specification gives the XML: Data for MINIMUM and BASIC WL, which are not invoices, Alternative otherwise.</summary>
    public static PdfAttachmentRelationship Relationship(PdfFacturXProfile profile)
        => profile is PdfFacturXProfile.Minimum or PdfFacturXProfile.BasicWL ? PdfAttachmentRelationship.Data : PdfAttachmentRelationship.Alternative;

    /// <summary>Whether <paramref name="guideline" />, as the XML declares it, is the profile's.</summary>
    public static bool Matches(PdfFacturXProfile profile, string guideline) => profile switch
    {
        PdfFacturXProfile.Minimum => guideline == "urn:factur-x.eu:1p0:minimum",
        PdfFacturXProfile.BasicWL => guideline == "urn:factur-x.eu:1p0:basicwl",
        PdfFacturXProfile.Basic => guideline == "urn:cen.eu:en16931:2017#compliant#urn:factur-x.eu:1p0:basic",
        PdfFacturXProfile.EN16931 => guideline == "urn:cen.eu:en16931:2017",
        PdfFacturXProfile.Extended => guideline == "urn:cen.eu:en16931:2017#conformant#urn:factur-x.eu:1p0:extended",
        PdfFacturXProfile.XRechnung => guideline.StartsWith("urn:cen.eu:en16931:2017#compliant#urn:xeinkauf.de:kosit:xrechnung_", StringComparison.Ordinal),
        _ => false,
    };

    /// <summary>
    ///     The guideline identifier a Cross Industry Invoice declares in
    ///     <c>ExchangedDocumentContext/GuidelineSpecifiedDocumentContextParameter/ID</c>; null when it declares none.
    /// </summary>
    /// <exception cref="XmlException">The bytes are not well-formed XML, or hold a document type declaration.</exception>
    public static string? Guideline(ReadOnlySpan<byte> xml)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreComments = true };
        using var stream = new MemoryStream(xml.ToArray(), writable: false);
        using var reader = XmlReader.Create(stream, settings);
        var inParameter = false;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.NamespaceURI == Ram)
            {
                if (reader.LocalName == "GuidelineSpecifiedDocumentContextParameter")
                    inParameter = !reader.IsEmptyElement;
                else if (inParameter && reader.LocalName == "ID")
                    return reader.ReadElementContentAsString().Trim();
            }
            else if (reader.NodeType == XmlNodeType.EndElement && reader.LocalName == "GuidelineSpecifiedDocumentContextParameter")
            {
                inParameter = false;
            }
        }

        return null;
    }

    /// <summary>The <c>fx</c> description, and the PDF/A extension schema that declares its four properties, as XMP.</summary>
    public static void AppendXmp(StringBuilder xml, PdfFacturXProfile profile, string fileName)
    {
        xml.Append("<rdf:Description rdf:about=\"\" xmlns:fx=\"").Append(Namespace).Append("\">")
            .Append("<fx:DocumentType>INVOICE</fx:DocumentType>")
            .Append("<fx:DocumentFileName>").Append(fileName).Append("</fx:DocumentFileName>")
            .Append("<fx:Version>1.0</fx:Version>")
            .Append("<fx:ConformanceLevel>").Append(Level(profile)).Append("</fx:ConformanceLevel>")
            .Append("</rdf:Description>\n");
        xml.Append("<rdf:Description rdf:about=\"\" xmlns:pdfaExtension=\"http://www.aiim.org/pdfa/ns/extension/\" xmlns:pdfaSchema=\"http://www.aiim.org/pdfa/ns/schema#\" xmlns:pdfaProperty=\"http://www.aiim.org/pdfa/ns/property#\">")
            .Append("<pdfaExtension:schemas><rdf:Bag><rdf:li rdf:parseType=\"Resource\">")
            .Append("<pdfaSchema:schema>Factur-X PDFA Extension Schema</pdfaSchema:schema>")
            .Append("<pdfaSchema:namespaceURI>").Append(Namespace).Append("</pdfaSchema:namespaceURI>")
            .Append("<pdfaSchema:prefix>fx</pdfaSchema:prefix>")
            .Append("<pdfaSchema:property><rdf:Seq>");
        Property(xml, "DocumentFileName", "The name of the embedded XML invoice file");
        Property(xml, "DocumentType", "INVOICE");
        Property(xml, "Version", "The version of the XML schema");
        Property(xml, "ConformanceLevel", "The conformance level of the embedded XML invoice");
        xml.Append("</rdf:Seq></pdfaSchema:property></rdf:li></rdf:Bag></pdfaExtension:schemas></rdf:Description>\n");

        static void Property(StringBuilder xml, string name, string description)
            => xml.Append("<rdf:li rdf:parseType=\"Resource\"><pdfaProperty:name>").Append(name)
                .Append("</pdfaProperty:name><pdfaProperty:valueType>Text</pdfaProperty:valueType><pdfaProperty:category>external</pdfaProperty:category><pdfaProperty:description>")
                .Append(description).Append("</pdfaProperty:description></rdf:li>");
    }
}
