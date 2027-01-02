using Pragmatic.Documents.Model;
using Pragmatic.Documents.Pdf.Layout;
using Pragmatic.Imaging.Codecs.Fonts;
using Pragmatic.Pdf.Archive;

namespace Pragmatic.Documents.Pdf;

/// <summary>
/// Renders a <see cref="DocumentModel"/> to PDF, in managed code: no native library, no font configuration
/// on the machine.
/// </summary>
public static class PdfRenderer
{
    /// <summary>
    /// Whether PDF rendering is available on the current platform. Always <see langword="true" />: the renderer
    /// is managed code and carries a font of its own (Noto Sans) for a machine that has none.
    /// </summary>
    public static bool IsSupported => true;

    /// <summary>Render a DocumentModel to PDF bytes.</summary>
    /// <exception cref="PdfRenderException">The document cannot be rendered as asked: an image the resources do not hold, a colour that is not one, a barcode its type cannot encode, a CMYK image or an encryption under PDF/A, an image without alternative text or a document without a title or language under PDF/UA.</exception>
    public static byte[] Render(DocumentModel model, PdfResources? resources = null, PdfRenderOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        options ??= PdfRenderOptions.Default;
        CheckAccessible(model, options);
        return ManagedPdfRenderer.Render(model, Layout(model, options), resources);
    }

    /// <summary>Render and write to a stream, page by page as each is laid out; the stream need not be seekable.</summary>
    /// <exception cref="PdfRenderException">The document cannot be rendered as asked.</exception>
    public static void RenderTo(Stream output, DocumentModel model, PdfResources? resources = null, PdfRenderOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(model);
        options ??= PdfRenderOptions.Default;
        CheckAccessible(model, options);
        ManagedPdfRenderer.RenderTo(output, model, Layout(model, options), resources);
    }

    private static ManagedPdfRenderOptions Layout(DocumentModel model, PdfRenderOptions options)
    {
        var attachments = DocumentAttachments.Of(model, options);
        var invoice = FacturXInvoice.Attach(options, attachments);
        if (invoice is not null)
            attachments = [.. attachments, invoice];
        CheckArchive(model, options, attachments);
        return new ManagedPdfRenderOptions
        {
            Now = options.Now,
            Culture = options.Culture,
            Compression = options.Compression,
            Fonts = options.CustomFonts is { Count: > 0 } custom ? MachineFonts.WithPackaged.With(Describe(custom)) : null,
            PreferPackagedFonts = options.PreferPackagedFonts,
            MaxImageDimension = options.MaxImageDimension,
            ImageQuality = options.ImageQuality,
            Encryption = options.Encryption,
            Conformance = options.Conformance,
            Attachments = attachments,
            OutputIntent = options.OutputIntent,
            FacturX = invoice is null ? null : (options.FacturX!.Profile, invoice.FileName),
        };
    }

    /// <summary>The conformance, its output intent and the attachments to embed, the model's and the options', checked together before anything is laid out.</summary>
    private static void CheckArchive(DocumentModel model, PdfRenderOptions options, IReadOnlyList<Pragmatic.Pdf.PdfAttachment> attachments)
    {
        var conformance = options.Conformance;
        if (!Enum.IsDefined(conformance))
            throw new PdfRenderException($"PdfRenderOptions.Conformance {(int)conformance} is not a conformance.");

        var pdfX = ConformanceLevel.IsPdfX(conformance);
        if (options.OutputIntent is { } intent)
        {
            if (!pdfX)
                throw new PdfRenderException($"PdfRenderOptions.OutputIntent is for PDF/X-4: under {ConformanceLevel.Name(conformance)} the output intent, when there is one, is sRGB.");
            if (intent.Profile is not { Length: >= 128 } || !IccProfiles.IsCmykOutput(intent.Profile))
                throw new PdfRenderException("PdfRenderOptions.OutputIntent.Profile is not an ICC profile of a CMYK output device: PDF/X-4 reads every colour against the press's CMYK.");
            if (string.IsNullOrWhiteSpace(intent.Identifier))
                throw new PdfRenderException("PdfRenderOptions.OutputIntent.Identifier is empty: name the printing condition, such as FOGRA39.");
        }
        else if (pdfX)
        {
            throw new PdfRenderException("A PDF/X-4 file needs PdfRenderOptions.OutputIntent: the CMYK profile of the press it is printed on.");
        }

        if (!ConformanceLevel.IsPdfA(conformance) && !pdfX)
            return;
        var name = ConformanceLevel.Name(conformance);
        if (options.Encryption is not null)
            throw new PdfRenderException($"A {name} file cannot be encrypted: drop the encryption or the conformance.");
        if (attachments.Count > 0 && !ConformanceLevel.AllowsAttachments(conformance))
            throw new PdfRenderException(ConformanceLevel.PdfAPart(conformance) == 2
                ? $"{name} allows no embedded files: use PDF/A-3{ConformanceLevel.PdfALevel(conformance)!.ToLowerInvariant()} for a document with attachments."
                : $"{name} allows no embedded files: use PDF/A-3b for a document with attachments.");
        if (pdfX && string.IsNullOrWhiteSpace(model.Title))
            throw new PdfRenderException("A PDF/X-4 file needs a title: set the document's Title.");
    }

    /// <summary>
    ///     What PDF/UA asks of the model, checked before anything is laid out: a title shown in the window, a language a screen
    ///     reader can speak, and alternative text for every image, which is named when it has none.
    /// </summary>
    private static void CheckAccessible(DocumentModel model, PdfRenderOptions options)
    {
        if (!ConformanceLevel.IsPdfUA(options.Conformance))
            return;
        if (string.IsNullOrWhiteSpace(model.Title))
            throw new PdfRenderException("A PDF/UA file needs a title: set the document's Title.");
        if (string.IsNullOrWhiteSpace(model.Language))
            throw new PdfRenderException("A PDF/UA file needs a language: set the document's Language (en-GB, it-IT…).");
        foreach (var section in model.Pages)
            AltText.Check(section.Content);
    }

    /// <summary>The caller's font files as faces, each parsed in full once: a file that is not a font fails here, before anything is laid out.</summary>
    private static FontFace[] Describe(IReadOnlyList<byte[]> fonts)
    {
        var faces = new FontFace[fonts.Count];
        for (var i = 0; i < fonts.Count; i++)
        {
            var bytes = fonts[i] ?? throw new PdfRenderException($"PdfRenderOptions.CustomFonts[{i}] is null.");
            TrueTypeFont font;
            try
            {
                font = TrueTypeFont.Parse(bytes);
            }
            catch (FontFormatException error)
            {
                throw new PdfRenderException($"PdfRenderOptions.CustomFonts[{i}] is not a font the renderer can read: {error.Message}", error);
            }
            catch (ArgumentOutOfRangeException error)
            {
                // A table shorter than its format promises.
                throw new PdfRenderException($"PdfRenderOptions.CustomFonts[{i}] is not a font the renderer can read: it is truncated.", error);
            }

            if (!font.HasGlyphOutlines)
                throw new PdfRenderException($"PdfRenderOptions.CustomFonts[{i}] ({font.FamilyName}) has no glyph outlines the renderer can draw.");
            faces[i] = new FontFace($"custom:{i}", font.FamilyName, font.SubfamilyName, font.WeightClass, font.IsItalic, true, () => bytes);
        }

        return faces;
    }
}
