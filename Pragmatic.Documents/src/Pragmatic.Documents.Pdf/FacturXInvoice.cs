using System.Xml;
using Pragmatic.Pdf;
using Pragmatic.Pdf.Archive;

namespace Pragmatic.Documents.Pdf;

/// <summary>A render's Factur-X invoice, checked and turned into the attachment that carries its XML.</summary>
internal static class FacturXInvoice
{
    /// <summary>The XML as the attachment Factur-X names; null when the options carry no invoice.</summary>
    /// <exception cref="PdfRenderException">
    ///     The conformance is not PDF/A-3, the profile is not one, the XML is missing or not well formed, its guideline
    ///     identifier is not the profile's, or another attachment has the XML's name.
    /// </exception>
    public static PdfAttachment? Attach(PdfRenderOptions options, IReadOnlyList<PdfAttachment> attachments)
    {
        if (options.FacturX is not { } invoice)
            return null;
        if (options.Conformance is not (PdfConformance.PdfA3b or PdfConformance.PdfA3u or PdfConformance.PdfA3a))
            throw new PdfRenderException("A Factur-X invoice is a PDF/A-3 file: set PdfRenderOptions.Conformance to PdfA3b, PdfA3u or PdfA3a.");
        if (!Enum.IsDefined(invoice.Profile))
            throw new PdfRenderException($"PdfFacturX.Profile {(int)invoice.Profile} is not a Factur-X profile.");
        if (invoice.Xml is not { Length: > 0 } xml)
            throw new PdfRenderException("PdfFacturX.Xml is empty: give the invoice's Cross Industry Invoice XML.");
        if (invoice.Relationship is { } given && !Enum.IsDefined(given))
            throw new PdfRenderException($"PdfFacturX.Relationship {(int)given} is not a relationship.");

        string? guideline;
        try
        {
            guideline = FacturXMetadata.Guideline(xml);
        }
        catch (XmlException error)
        {
            throw new PdfRenderException($"PdfFacturX.Xml is not well-formed XML: {error.Message}", error);
        }

        if (guideline is null)
            throw new PdfRenderException("PdfFacturX.Xml declares no guideline: a Cross Industry Invoice names its profile in ExchangedDocumentContext/GuidelineSpecifiedDocumentContextParameter/ID.");
        if (!FacturXMetadata.Matches(invoice.Profile, guideline))
            throw new PdfRenderException($"PdfFacturX.Xml declares the guideline '{guideline}', which is not the {FacturXMetadata.Level(invoice.Profile)} profile's: set PdfFacturX.Profile to the profile the XML follows.");

        var fileName = FacturXMetadata.FileName(invoice.Profile);
        foreach (var attachment in attachments)
        {
            if (string.Equals(attachment.FileName, fileName, StringComparison.Ordinal))
                throw new PdfRenderException($"An attachment is already named '{fileName}', the name the Factur-X invoice's XML is attached under.");
        }

        return new PdfAttachment
        {
            FileName = fileName,
            Content = xml,
            MimeType = "text/xml",
            Description = "Factur-X Invoice",
            Relationship = invoice.Relationship ?? FacturXMetadata.Relationship(invoice.Profile),
            Modified = options.Now,
        };
    }
}
