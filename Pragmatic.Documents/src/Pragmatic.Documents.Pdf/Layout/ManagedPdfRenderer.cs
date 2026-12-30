using Pragmatic.Documents.Model;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>Renders a <see cref="DocumentModel" /> to PDF in managed code, writing each page to the stream as it is laid out.</summary>
internal static class ManagedPdfRenderer
{
    /// <param name="model">The document.</param>
    /// <param name="options">Clock, culture, compression, fonts, images.</param>
    /// <param name="resources">Image bytes (PNG or JPEG) by the name an <see cref="ImageNode" /> uses as <c>resource:name</c>.</param>
    public static byte[] Render(DocumentModel model, ManagedPdfRenderOptions? options = null, IReadOnlyDictionary<string, byte[]>? resources = null)
    {
        using var output = new PooledOutputStream();
        RenderTo(output, model, options, resources);
        return output.ToArray();
    }

    /// <summary>Renders into <paramref name="output" />, page by page; the stream need not be seekable.</summary>
    public static void RenderTo(Stream output, DocumentModel model, ManagedPdfRenderOptions? options = null, IReadOnlyDictionary<string, byte[]>? resources = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(model);
        using var layout = new DocumentLayout(output, options ?? ManagedPdfRenderOptions.Default, model.Title, resources);
        layout.Render(model);
    }
}
