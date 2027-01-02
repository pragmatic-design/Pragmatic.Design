using Pragmatic.Documents.Model;
using Pragmatic.Pdf;
using Pragmatic.Pdf.Archive;
using Pragmatic.Pdf.Objects;

namespace Pragmatic.Documents.Pdf.Layout;

internal sealed partial class DocumentLayout
{
    private const double PointsPerMillimetre = 72 / 25.4;

    /// <summary>The bleed the model asks for, in millimetres; a section's own replaces it.</summary>
    private double _documentBleed;

    /// <summary>
    ///     What the conformance asks before anything is laid out: PDF/A-1b refuses transparency, and PDF/X-4 writes RGB as
    ///     ICC-based sRGB, since its output intent is CMYK and DeviceRGB has nothing to be read against.
    /// </summary>
    private void BeginConformance(DocumentModel model)
    {
        _documentBleed = model.Bleed ?? 0;
        CheckBleed(_documentBleed, "The document's bleed");
        for (var i = 0; i < model.Pages.Count; i++)
        {
            if (model.Pages[i].Bleed is { } bleed)
                CheckBleed(bleed, $"The bleed of section {i + 1}");
        }

        if (_options.Conformance == PdfConformance.PdfA1b)
        {
            if (Translucent(model.Watermark) || model.Pages.Any(static p => Translucent(p.Watermark)))
                throw new PdfRenderException("PDF/A-1b allows no transparency: a watermark has an opacity below 1. Set it to 1, or use PDF/A-2b.");
        }

        if (ConformanceLevel.IsPdfX(_options.Conformance))
        {
            var profile = _document.File.WriteStream(new PdfDictionary().Set("N", 3), SrgbProfile.Bytes);
            var srgb = new PdfArray(new PdfName("ICCBased"), new PdfIndirect(profile));
            _rgbSpace = "sRGB";
            _colourSpaces[_rgbSpace] = srgb;
            _images.RgbSpace = srgb;
        }

        static bool Translucent(Watermark? watermark) => watermark is { Opacity: < 1 };

        static void CheckBleed(double bleed, string name)
        {
            if (!double.IsFinite(bleed) || bleed < 0)
                throw new PdfRenderException($"{name} is {bleed.ToString(System.Globalization.CultureInfo.InvariantCulture)} mm: it is 0 or more.");
        }
    }

    /// <summary>
    ///     The bleed of the page that closes, in points; null for a page with none outside PDF/X, whose pages all carry a trim
    ///     box.
    /// </summary>
    private double? Bleed()
    {
        var bleed = (_section.Bleed ?? _documentBleed) * PointsPerMillimetre;
        return bleed > 0 || ConformanceLevel.IsPdfX(_options.Conformance) ? bleed : null;
    }

    /// <summary>
    ///     The metadata the conformance declares: the XMP packet, the attachments, the output intent, and what PDF/X and
    ///     PDF/A-4 ask of the information dictionary. Returns the dictionary to write, or null for none.
    /// </summary>
    private PdfDictionary? Archive(DocumentModel model, PdfDictionary info)
    {
        var conformance = _options.Conformance;
        var part = ConformanceLevel.PdfAPart(conformance);
        var pdfX = ConformanceLevel.IsPdfX(conformance);
        DateTimeOffset? created = model.CreatedDate;
        DateTimeOffset? modified = null;
        if (pdfX)
        {
            // PDF/X asks for both dates, in the information dictionary and in the XMP, and for the trapping to be stated.
            created ??= _options.Now ?? DateTimeOffset.UtcNow;
            modified = created;
            info.Set("CreationDate", PdfDate(created.Value)).Set("ModDate", PdfDate(created.Value))
                .Set("Trapped", new PdfName("False"))
                .SetText("GTS_PDFXVersion", "PDF/X-4");
        }

        _document.Catalog.Set("Metadata", XmpMetadata.Write(_document.File, model.Title, model.Author, model.Subject, model.Keywords, created, Producer,
            part, ConformanceLevel.PdfALevel(conformance), ConformanceLevel.IsPdfUA(conformance) ? 1 : 0,
            modified, pdfX ? "PDF/X-4" : null, _options.FacturX));
        if (_options.Attachments.Count > 0)
            EmbedAttachments();
        if (part > 0)
            OutputIntent("GTS_PDFA1", SrgbProfile.Bytes, 3, SrgbProfile.Description, SrgbProfile.Description, "http://www.color.org");
        if (pdfX && _options.OutputIntent is { } press)
            OutputIntent("GTS_PDFX", press.Profile, 4, press.Identifier, press.Condition ?? press.Identifier, press.RegistryName);

        // PDF/A-4 keeps the metadata in the XMP alone: the information dictionary, deprecated by PDF 2.0, is left out
        // (ISO 19005-4 §6.7.3).
        return conformance == PdfConformance.PdfA4 ? null : info;
    }

    /// <summary>The output intent every device colour in the file is read against, from the profile given.</summary>
    private void OutputIntent(string subtype, byte[] profile, int components, string identifier, string description, string registry)
    {
        var stream = _document.File.WriteStream(new PdfDictionary().Set("N", components), profile);
        var intent = _document.File.Write(new PdfDictionary()
            .Set("Type", "OutputIntent")
            .Set("S", subtype)
            .SetText("OutputConditionIdentifier", identifier)
            .SetText("Info", description)
            .SetText("RegistryName", registry)
            .Set("DestOutputProfile", stream));
        _document.Catalog.Set("OutputIntents", new PdfArray().Add(intent));
    }
}
