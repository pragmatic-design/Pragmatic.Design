using System.Text;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;

namespace Pragmatic.Pdf.Tests.Rendering;

/// <summary>
///     Pages written for one rendering test each: a content stream, the resources it names, and the page's boxes. At the
///     default 72 dpi a 200 × 100 page is 200 × 100 pixels, and the point (x, y) of the page is the pixel (x, 100 - y).
/// </summary>
internal static class RenderFiles
{
    /// <summary>A file of one page holding <paramref name="content" />, with the resources the callback writes and the page entries it sets.</summary>
    public static byte[] Page(string content, Func<PdfFileWriter, PdfDictionary>? resources = null, Action<PdfDictionary>? page = null,
        double width = 200, double height = 100, Action<PdfDictionary>? catalog = null, PdfCompression compression = PdfCompression.Flate) =>
        Page(Encoding.Latin1.GetBytes(content), resources, page, width, height, catalog, compression);

    /// <summary>
    ///     As <see cref="Page(string, Func{PdfFileWriter, PdfDictionary}?, Action{PdfDictionary}?, double, double, Action{PdfDictionary}?, PdfCompression)" />,
    ///     for content holding binary data. <paramref name="catalog" /> sets catalog entries, after the resources are written;
    ///     <paramref name="compression" /> is the content stream's.
    /// </summary>
    public static byte[] Page(byte[] content, Func<PdfFileWriter, PdfDictionary>? resources = null, Action<PdfDictionary>? page = null,
        double width = 200, double height = 100, Action<PdfDictionary>? catalog = null, PdfCompression compression = PdfCompression.Flate)
    {
        using var output = new MemoryStream();
        using (var writer = new PdfDocumentWriter(output))
        {
            var dictionary = new PdfDictionary()
                .Set("MediaBox", PdfArray.OfNumbers(0, 0, width, height))
                .Set("Contents", writer.File.WriteStream(new PdfDictionary(), content, compression));
            if (resources is not null)
                dictionary.Set("Resources", resources(writer.File));
            page?.Invoke(dictionary);
            catalog?.Invoke(writer.Catalog);
            writer.AddPage(dictionary);
            writer.Finish();
        }

        return output.ToArray();
    }

    /// <summary>An image XObject of <paramref name="width" /> × <paramref name="height" /> samples, with the entries the callback adds.</summary>
    public static PdfReference Image(PdfFileWriter file, int width, int height, PdfObject colorSpace, int bits, byte[] samples,
        Action<PdfDictionary>? entries = null)
    {
        var dictionary = new PdfDictionary().Set("Type", "XObject").Set("Subtype", "Image").Set("Width", width).Set("Height", height)
            .Set("ColorSpace", colorSpace).Set("BitsPerComponent", bits);
        entries?.Invoke(dictionary);
        return file.WriteStream(dictionary, samples);
    }

    /// <summary>Resources holding image or form XObjects by name.</summary>
    public static PdfDictionary XObjects(params (string Name, PdfReference Reference)[] xobjects)
    {
        var names = new PdfDictionary();
        foreach (var (name, reference) in xobjects)
            names.Set(name, reference);
        return new PdfDictionary().Set("XObject", names);
    }

    /// <summary>Page 1 rendered, or the test fails with the reason.</summary>
    public static PixelBuffer Render(byte[] pdf, PdfPageRenderOptions? options = null) => Ok(Open(pdf).RenderPage(1, options));

    /// <summary>The pixel at (<paramref name="x" />, <paramref name="y" />) is the colour within <paramref name="tolerance" /> on each channel, and opaque.</summary>
    public static void AssertPixel(PixelBuffer image, int x, int y, int r, int g, int b, int tolerance = 2)
    {
        var pixel = image.Row(y).Slice(x * 4, 4);
        var actual = (pixel[0], pixel[1], pixel[2], pixel[3]);
        Assert.True(Math.Abs(pixel[0] - r) <= tolerance && Math.Abs(pixel[1] - g) <= tolerance && Math.Abs(pixel[2] - b) <= tolerance && pixel[3] == 255,
            $"Pixel ({x}, {y}) is {actual}, expected ({r}, {g}, {b}, 255) within {tolerance}.");
    }

    public static void AssertWhite(PixelBuffer image, int x, int y) => AssertPixel(image, x, y, 255, 255, 255);
}
