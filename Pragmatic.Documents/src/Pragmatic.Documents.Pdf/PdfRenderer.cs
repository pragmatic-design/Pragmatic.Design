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
    /// <exception cref="PdfRenderException">The document cannot be rendered as asked: an image the resources do not hold, a colour that is not one, a barcode its type cannot encode.</exception>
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

    private static ManagedPdfRenderOptions Layout(PdfRenderOptions options) => new()
    {
        Now = options.Now,
        Culture = options.Culture,
        Compression = options.Compression,
        Fonts = options.CustomFonts is { Count: > 0 } custom ? MachineFonts.WithPackaged.With(Describe(custom)) : null,
        PreferPackagedFonts = options.PreferPackagedFonts,
        MaxImageDimension = options.MaxImageDimension,
        ImageQuality = options.ImageQuality,
        Encryption = options.Encryption,
    };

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
