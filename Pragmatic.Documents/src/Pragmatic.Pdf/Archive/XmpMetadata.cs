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
    ///     Writes the packet; <paramref name="pdfAPart" /> is the PDF/A part (2 or 3) for the <c>pdfaid</c> schema at
    ///     <paramref name="pdfALevel" /> (B, U or A), 0 for none; <paramref name="pdfUAPart" /> the PDF/UA part for the
    ///     <c>pdfuaid</c> schema, 0 for none.
    /// </summary>
    public static PdfReference Write(IPdfObjectWriter file, string? title, string? author, string? subject, string? keywords, DateTimeOffset? created, string producer, int pdfAPart = 0, string pdfALevel = "B", int pdfUAPart = 0)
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
        if (created is { } date)
            xml.Append("<xmp:CreateDate>").Append(date.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture)).Append("</xmp:CreateDate>\n");
        xml.Append("</rdf:Description>\n");
        if (pdfAPart > 0)
            xml.Append("<rdf:Description rdf:about=\"\" xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\"><pdfaid:part>").Append(pdfAPart).Append("</pdfaid:part><pdfaid:conformance>").Append(pdfALevel).Append("</pdfaid:conformance></rdf:Description>\n");
        if (pdfUAPart > 0)
            xml.Append("<rdf:Description rdf:about=\"\" xmlns:pdfuaid=\"http://www.aiim.org/pdfua/ns/id/\"><pdfuaid:part>").Append(pdfUAPart).Append("</pdfuaid:part></rdf:Description>\n");
        xml.Append("</rdf:RDF>\n</x:xmpmeta>\n<?xpacket end=\"w\"?>");

        var dictionary = new PdfDictionary().Set("Type", "Metadata").Set("Subtype", "XML");
        return file.WriteStream(dictionary, Encoding.UTF8.GetBytes(xml.ToString()), PdfCompression.None);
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
