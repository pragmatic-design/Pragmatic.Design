using Pragmatic.Documents.Model;
using System.Globalization;
using System.Text;
using Pragmatic.Documents.Pdf.Layout;
using Pragmatic.Imaging;
using UglyToad.PdfPig;

namespace Pragmatic.Documents.Pdf.Tests.Layout;

/// <summary>
///     Images (PNG with and without alpha, JPEG) go into a page and come back out of PdfPig with their size in
///     samples, their placement in points, and pixels it can decode.
/// </summary>
public class ImageTests
{
    private static readonly ManagedPdfRenderOptions Fixed = new() { Now = new DateTimeOffset(2026, 10, 18, 12, 0, 0, TimeSpan.Zero) };

    [Theory]
    [InlineData("png-rgb", 64, 40)]
    [InlineData("png-alpha", 64, 40)]
    [InlineData("jpeg", 64, 40)]
    public void An_image_is_placed_at_its_size_and_decodes(string kind, int pixelsWide, int pixelsHigh)
    {
        var bytes = Encode(kind, pixelsWide, pixelsHigh);
        var model = new DocumentBuilder().Page(p => p.Image("resource:logo", width: 40, height: 25)).Build();
        var resources = new Dictionary<string, byte[]> { ["logo"] = bytes };

        var pdf = ManagedPdfRenderer.Render(model, Fixed, resources);

        using var document = PdfDocument.Open(pdf);
        var page = document.GetPage(1);
        var image = Assert.Single(page.GetImages());
        Assert.Equal(pixelsWide, image.WidthInSamples);
        Assert.Equal(pixelsHigh, image.HeightInSamples);
        Assert.Equal(40 * 72 / 25.4, image.BoundingBox.Width, 2);
        Assert.Equal(25 * 72 / 25.4, image.BoundingBox.Height, 2);
        Assert.Equal(25 * 72 / 25.4, image.BoundingBox.Left, 2); // the left margin
        Assert.Equal(841.89 - 25 * 72 / 25.4, image.BoundingBox.Top, 1); // the top margin

        if (kind == "jpeg")
            Assert.True(image.RawMemory.Length > 100 && image.RawMemory.Span[0] == 0xFF && image.RawMemory.Span[1] == 0xD8, "the JPEG is not passed through as it is");
        else
            Assert.True(image.TryGetPng(out var decoded) && decoded.Length > 0, "PdfPig cannot decode the image");
    }

    [Fact]
    public void A_data_uri_and_a_missing_resource_behave_as_documented()
    {
        var png = Encode("png-rgb", 8, 8);
        var model = new DocumentBuilder().Page(p => p.Image("data:image/png;base64," + Convert.ToBase64String(png), width: 10)).Build();
        using var document = PdfDocument.Open(ManagedPdfRenderer.Render(model, Fixed));
        var image = Assert.Single(document.GetPage(1).GetImages());
        Assert.Equal(10 * 72 / 25.4, image.BoundingBox.Width, 2);
        Assert.Equal(10 * 72 / 25.4, image.BoundingBox.Height, 2); // square source, one side given: the aspect holds

        var missing = new DocumentBuilder().Page(p => p.Image("resource:nope", width: 10)).Build();
        var error = Assert.Throws<PdfRenderException>(() => ManagedPdfRenderer.Render(missing, Fixed));
        Assert.Contains("nope", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_same_image_used_twice_is_written_once()
    {
        var png = Encode("png-rgb", 16, 16);
        var model = new DocumentBuilder().Page(p => p.Image("resource:a", width: 20).Image("resource:a", width: 30)).Build();
        var pdf = ManagedPdfRenderer.Render(model, Fixed, new Dictionary<string, byte[]> { ["a"] = png });

        using var document = PdfDocument.Open(pdf);
        var images = document.GetPage(1).GetImages().ToList();
        Assert.Equal(2, images.Count);
        Assert.Equal(20 * 72 / 25.4, images[0].BoundingBox.Width, 2);
        Assert.Equal(30 * 72 / 25.4, images[1].BoundingBox.Width, 2);
        // One XObject stream in the file: the second use is a second Do, not a second image.
        Assert.Equal(1, CountOccurrences(pdf, "/Subtype /Image"u8));
    }

    private static int CountOccurrences(byte[] haystack, ReadOnlySpan<byte> needle)
    {
        var count = 0;
        var span = haystack.AsSpan();
        int index;
        while ((index = span.IndexOf(needle)) >= 0)
        {
            count++;
            span = span[(index + needle.Length)..];
        }

        return count;
    }

    /// <summary>A blue circle on white, or on nothing for "png-alpha", drawn as SVG and encoded by Pragmatic.Imaging.</summary>
    private static byte[] Encode(string kind, int width, int height)
    {
        var invariant = CultureInfo.InvariantCulture;
        var background = kind == "png-alpha" ? "" : $"<rect width=\"{width}\" height=\"{height}\" fill=\"#FFFFFF\"/>";
        var svg = string.Create(invariant,
            $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{width}\" height=\"{height}\">{background}<circle cx=\"{width / 2f}\" cy=\"{height / 2f}\" r=\"{Math.Min(width, height) / 3f}\" fill=\"#6495ED\"/></svg>");
        using var image = ImagePipeline.LoadSvg(Encoding.UTF8.GetBytes(svg), width, height);
        return image.Encode(kind == "jpeg" ? ImageFormat.Jpeg : ImageFormat.Png, 90);
    }
}
