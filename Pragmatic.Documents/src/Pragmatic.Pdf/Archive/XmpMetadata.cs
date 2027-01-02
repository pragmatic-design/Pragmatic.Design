using System.Globalization;
using System.Text;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Pdf.Archive;

/// <summary>
///     The document's metadata as an XMP packet (ISO 16684-1), the form PDF/A requires and readers show
///     next to the information dictionary: Dublin Core title, creator and description, the PDF schema's
///     keywords and producer, the creation date. Written uncompressed, as the packet is meant to be found.
/// </summary>
internal static class XmpMetadata
{
    /// <summary>
    ///     Writes the packet; <paramref name="pdfAPart" /> is the PDF/A part (1 to 4) for the <c>pdfaid</c> schema at
    ///     <paramref name="pdfALevel" /> (B, U or A; null for PDF/A-4, which declares the revision instead), 0 for none;
    ///     <paramref name="pdfUAPart" /> the PDF/UA part for the <c>pdfuaid</c> schema, 0 for none. <paramref name="modified" />
    ///     is the modification date, written with the metadata date, null to leave both out; <paramref name="pdfXVersion" />
    ///     the PDF/X version for the <c>pdfxid</c> schema (<c>PDF/X-4</c>), with the trapping, the document and version
    ///     identifiers and the rendition class it asks for, null for none; <paramref name="facturX" /> the Factur-X profile
    ///     and file name for the <c>fx</c> schema and its extension schema, null for none; <paramref name="creatorTool" /> the
    ///     application that made the original, the information dictionary's <c>Creator</c>, null for none.
    /// </summary>
    public static PdfReference Write(IPdfObjectWriter file, string? title, string? author, string? subject, string? keywords, DateTimeOffset? created, string producer, int pdfAPart = 0, string? pdfALevel = "B", int pdfUAPart = 0,
        DateTimeOffset? modified = null, string? pdfXVersion = null, (PdfFacturXProfile Profile, string FileName)? facturX = null, string? creatorTool = null)
    {
        var xml = new StringBuilder(1024);
        xml.Append("<?xpacket begin=\"﻿\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?>\n");
        xml.Append("<x:xmpmeta xmlns:x=\"adobe:ns:meta/\">\n<rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">\n");
        xml.Append("<rdf:Description rdf:about=\"\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\" xmlns:pdf=\"http://ns.adobe.com/pdf/1.3/\" xmlns:xmp=\"http://ns.adobe.com/xap/1.0/\">\n");
        if (title is not null)
            xml.Append("<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">").Append(Escape(title)).Append("</rdf:li></rdf:Alt></dc:title>\n");
        if (author is not null)
            xml.Append("<dc:creator><rdf:Seq><rdf:li>").Append(Escape(author)).Append("</rdf:li></rdf:Seq></dc:creator>\n");
        if (subject is not null)
            xml.Append("<dc:description><rdf:Alt><rdf:li xml:lang=\"x-default\">").Append(Escape(subject)).Append("</rdf:li></rdf:Alt></dc:description>\n");
        if (keywords is not null)
            xml.Append("<pdf:Keywords>").Append(Escape(keywords)).Append("</pdf:Keywords>\n");
        xml.Append("<pdf:Producer>").Append(Escape(producer)).Append("</pdf:Producer>\n");
        if (creatorTool is not null)
            xml.Append("<xmp:CreatorTool>").Append(Escape(creatorTool)).Append("</xmp:CreatorTool>\n");
        if (created is { } date)
            xml.Append("<xmp:CreateDate>").Append(Date(date)).Append("</xmp:CreateDate>\n");
        if (modified is { } changed)
        {
            xml.Append("<xmp:ModifyDate>").Append(Date(changed)).Append("</xmp:ModifyDate>\n");
            xml.Append("<xmp:MetadataDate>").Append(Date(changed)).Append("</xmp:MetadataDate>\n");
        }
        xml.Append("</rdf:Description>\n");
        if (pdfAPart > 0)
        {
            xml.Append("<rdf:Description rdf:about=\"\" xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\"><pdfaid:part>").Append(pdfAPart).Append("</pdfaid:part>");
            // PDF/A-4 names the revision of ISO 19005-4 and, in its base profile, no conformance level (ISO 19005-4 §6.7.3.2).
            if (pdfALevel is null)
                xml.Append("<pdfaid:rev>2020</pdfaid:rev>");
            else
                xml.Append("<pdfaid:conformance>").Append(pdfALevel).Append("</pdfaid:conformance>");
            xml.Append("</rdf:Description>\n");
        }
        if (pdfUAPart > 0)
            xml.Append("<rdf:Description rdf:about=\"\" xmlns:pdfuaid=\"http://www.aiim.org/pdfua/ns/id/\"><pdfuaid:part>").Append(pdfUAPart).Append("</pdfuaid:part></rdf:Description>\n");
        if (pdfXVersion is not null)
        {
            // The identifiers are derived from the metadata, not drawn at random: the same document gives the same file.
            var id = Identifier(title, created, producer);
            xml.Append("<rdf:Description rdf:about=\"\" xmlns:pdfxid=\"http://www.npes.org/pdfx/ns/id/\"><pdfxid:GTS_PDFXVersion>").Append(pdfXVersion).Append("</pdfxid:GTS_PDFXVersion></rdf:Description>\n");
            xml.Append("<rdf:Description rdf:about=\"\" xmlns:pdf=\"http://ns.adobe.com/pdf/1.3/\"><pdf:Trapped>False</pdf:Trapped></rdf:Description>\n");
            xml.Append("<rdf:Description rdf:about=\"\" xmlns:xmpMM=\"http://ns.adobe.com/xap/1.0/mm/\"><xmpMM:DocumentID>uuid:").Append(id)
                .Append("</xmpMM:DocumentID><xmpMM:InstanceID>uuid:").Append(id)
                .Append("</xmpMM:InstanceID><xmpMM:VersionID>1</xmpMM:VersionID><xmpMM:RenditionClass>default</xmpMM:RenditionClass></rdf:Description>\n");
        }
        if (facturX is { } invoice)
            FacturXMetadata.AppendXmp(xml, invoice.Profile, invoice.FileName);
        xml.Append("</rdf:RDF>\n</x:xmpmeta>\n<?xpacket end=\"w\"?>");

        var dictionary = new PdfDictionary().Set("Type", "Metadata").Set("Subtype", "XML");
        return file.WriteStream(dictionary, Encoding.UTF8.GetBytes(xml.ToString()), PdfCompression.None);
    }

    /// <summary>A date as XMP writes it, with its offset: the form the information dictionary's date must match.</summary>
    public static string Date(DateTimeOffset date) => date.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);

    private static Guid Identifier(string? title, DateTimeOffset? created, string producer)
    {
        Span<byte> hash = stackalloc byte[32];
        System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes($"{title}\n{created?.ToUnixTimeSeconds()}\n{producer}"), hash);
        return new Guid(hash[..16]);
    }

    private static string Escape(string text)
    {
        if (text.AsSpan().IndexOfAny("<>&\"") < 0)
            return text;
        var escaped = new StringBuilder(text.Length + 16);
        foreach (var c in text)
        {
            switch (c)
            {
                case '<': escaped.Append("&lt;"); break;
                case '>': escaped.Append("&gt;"); break;
                case '&': escaped.Append("&amp;"); break;
                case '"': escaped.Append("&quot;"); break;
                default: escaped.Append(c); break;
            }
        }

        return escaped.ToString();
    }
}
