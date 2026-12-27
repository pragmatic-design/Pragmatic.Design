using Pragmatic.Documents.Model;
using Pragmatic.Documents.Pdf.Layout;
using Pragmatic.Imaging.Codecs.Fonts;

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
    /// <exception cref="PdfRenderException">The document cannot be rendered as asked: an image the resources do not hold, a colour that is not one, a barcode its type cannot encode, a CMYK image or an encryption under PDF/A.</exception>
    public static byte[] Render(DocumentModel model, PdfResources? resources = null, PdfRenderOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        return ManagedPdfRenderer.Render(model, Layout(options ?? PdfRenderOptions.Default), resources);
    }

    /// <summary>Render and write to a stream, page by page as each is laid out; the stream need not be seekable.</summary>
    /// <exception cref="PdfRenderException">The document cannot be rendered as asked.</exception>
    public static void RenderTo(Stream output, DocumentModel model, PdfResources? resources = null, PdfRenderOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(model);
        ManagedPdfRenderer.RenderTo(output, model, Layout(options ?? PdfRenderOptions.Default), resources);
    }

    private static ManagedPdfRenderOptions Layout(PdfRenderOptions options)
    {
        CheckArchive(options);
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
            Attachments = options.Attachments ?? [],
        };
    }

    /// <summary>The conformance and the attachments asked for, checked together before anything is laid out.</summary>
    private static void CheckArchive(PdfRenderOptions options)
    {
        if (!Enum.IsDefined(options.Conformance))
            throw new PdfRenderException($"PdfRenderOptions.Conformance {(int)options.Conformance} is not a conformance.");
        var attachments = options.Attachments ?? [];
        for (var i = 0; i < attachments.Count; i++)
        {
            var attachment = attachments[i] ?? throw new PdfRenderException($"PdfRenderOptions.Attachments[{i}] is null.");
            if (string.IsNullOrEmpty(attachment.FileName))
                throw new PdfRenderException($"PdfRenderOptions.Attachments[{i}] has no file name.");
            if (string.IsNullOrEmpty(attachment.MimeType))
                throw new PdfRenderException($"PdfRenderOptions.Attachments[{i}] ('{attachment.FileName}') has no MIME type.");
        }

        if (options.Conformance == Pragmatic.Pdf.PdfConformance.None)
            return;
        if (options.Encryption is not null)
            throw new PdfRenderException("A PDF/A file cannot be encrypted: drop the encryption or the conformance.");
        if (options.Conformance == Pragmatic.Pdf.PdfConformance.PdfA2b && attachments.Count > 0)
            throw new PdfRenderException("PDF/A-2b allows no embedded files: use PDF/A-3b for a document with attachments.");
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
