using Pragmatic.Pdf.Graphics;
using Pragmatic.Pdf.Objects;

namespace Pragmatic.Documents.Pdf.Layout;

internal sealed partial class DocumentLayout
{
    private readonly Dictionary<string, PdfObject> _colourSpaces = new(StringComparer.Ordinal);

    /// <summary>The resource name RGB colours are written in, an ICC-based sRGB, when the output intent is not RGB; null for DeviceRGB.</summary>
    private string? _rgbSpace;

    /// <summary>Sets a content stream to write colours as this document's output intent asks.</summary>
    private void Prepare(ContentStreamBuilder content) => content.RgbSpace = _rgbSpace;

    /// <summary>Takes the colour spaces a stream named into the shared resources, one definition per name.</summary>
    private void CollectColourSpaces(ContentStreamBuilder content)
    {
        // Under PDF/A the streams name no colour space of their own: the only one there could be is a spot colour's.
        if (ConformanceLevel.IsPdfA(_options.Conformance) && (content.UsesCmyk || content.ColourSpaces.Count > 0))
            throw new PdfRenderException($"The document uses a CMYK or spot colour: a {ConformanceLevel.Name(_options.Conformance)} file, whose output intent is sRGB, cannot hold it. Use an RGB colour, or PDF/X-4 for print.");

        foreach (var (name, definition) in content.ColourSpaces)
            Paint.Add(_colourSpaces, name, definition);
    }

    /// <summary>The <c>/ColorSpace</c> dictionary for the shared resources; null when no stream names one.</summary>
    private PdfDictionary? ColourSpaces()
    {
        if (_colourSpaces.Count == 0)
            return null;
        var spaces = new PdfDictionary();
        foreach (var (name, definition) in _colourSpaces.OrderBy(static s => s.Key, StringComparer.Ordinal))
            spaces.Set(name, definition);
        return spaces;
    }
}
