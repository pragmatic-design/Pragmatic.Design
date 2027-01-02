using Pragmatic.Pdf.Archive;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Writing;
using Pragmatic.Pdf.Graphics;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>
///     The images one document shows: each distinct source is parsed and written once, as an XObject
///     named in the shared resources, and drawn as many times as the model asks.
/// </summary>
internal sealed class DocumentImages
{
    private readonly IPdfObjectWriter _file;
    private readonly IReadOnlyDictionary<string, byte[]>? _resources;
    private readonly ManagedPdfRenderOptions _options;
    private readonly Dictionary<string, (string Name, PdfReference Reference, PdfImage Image)> _images = new(StringComparer.Ordinal);

    public DocumentImages(IPdfObjectWriter file, IReadOnlyDictionary<string, byte[]>? resources, ManagedPdfRenderOptions? options = null)
    {
        _file = file;
        _resources = resources;
        _options = options ?? ManagedPdfRenderOptions.Default;
    }

    public int Count => _images.Count;

    /// <summary>The colour space RGB images are written in when the output intent is not RGB, an ICC-based sRGB; null for DeviceRGB.</summary>
    public PdfObject? RgbSpace { get; set; }

    /// <summary>The image a node's source names, written on first use: <c>resource:name</c> from the resources, or a <c>data:</c> URI.</summary>
    public (string Name, PdfImage Image) Get(string source)
    {
        if (_images.TryGetValue(source, out var known))
            return (known.Name, known.Image);

        var bytes = Load(source);
        PdfImage image;
        try
        {
            image = ImageProcessing.Prepare(bytes, _options.MaxImageDimension, _options.ImageQuality);
        }
        catch (PdfImageException error)
        {
            throw new PdfRenderException($"The image '{Describe(source)}' cannot be used: {error.Message}");
        }

        if (ConformanceLevel.IsPdfA(_options.Conformance) && image.ColorSpace is PdfName { Value: "DeviceCMYK" })
            throw new PdfRenderException($"The image '{Describe(source)}' is CMYK: a PDF/A file, whose output intent is sRGB, cannot hold it. Convert it to RGB first.");
        if (_options.Conformance == Pragmatic.Pdf.PdfConformance.PdfA1b && image.SoftMask is not null)
            throw new PdfRenderException($"The image '{Describe(source)}' has an alpha channel: PDF/A-1b allows no transparency. Flatten it onto a background first, or use PDF/A-2b.");

        var name = "Im" + (_images.Count + 1);
        var reference = image.Write(_file, RgbSpace);
        _images[source] = (name, reference, image);
        return (name, image);
    }

    /// <summary>The <c>/XObject</c> dictionary for the shared resources.</summary>
    public PdfDictionary Resources()
    {
        var xobjects = new PdfDictionary();
        foreach (var (name, reference, _) in _images.Values)
            xobjects.Set(name, reference);
        return xobjects;
    }

    private byte[] Load(string source)
    {
        if (source.StartsWith("resource:", StringComparison.Ordinal))
        {
            var name = source["resource:".Length..];
            if (_resources is not null && _resources.TryGetValue(name, out var bytes))
                return bytes;
            throw new PdfRenderException($"The image resource '{name}' was not given to the renderer.");
        }

        if (source.StartsWith("data:", StringComparison.Ordinal))
        {
            var comma = source.IndexOf(',', StringComparison.Ordinal);
            if (comma < 0 || !source.AsSpan(0, comma).EndsWith(";base64", StringComparison.Ordinal))
                throw new PdfRenderException("An image data: URI must be base64 encoded.");
            try
            {
                return Convert.FromBase64String(source[(comma + 1)..]);
            }
            catch (FormatException ex)
            {
                throw new PdfRenderException("The image data: URI is not valid base64.", ex);
            }
        }

        throw new PdfRenderException($"The image source '{Describe(source)}' is not a resource: name or a data: URI; files and URLs are not read by the renderer.");
    }

    private static string Describe(string source) => source.Length > 64 ? source[..64] + "…" : source;
}
