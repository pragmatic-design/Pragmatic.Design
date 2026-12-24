using Pragmatic.Documents.Model;
using Pragmatic.Documents.Pdf.Layout;
using Pragmatic.Imaging;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using UglyToad.PdfPig;

namespace Pragmatic.Documents.Pdf.Tests.Layout;

/// <summary>
///     Images through the managed imaging library: an interlaced PNG decoded to the right pixels with
///     its alpha as a soft mask; a large PNG and JPEG resampled to <c>MaxImageDimension</c>, the JPEG
///     re-encoded at <c>ImageQuality</c>; small images untouched.
/// </summary>
public class ImageProcessingTests
{
    private static readonly ManagedPdfRenderOptions Fixed = new() { Now = new DateTimeOffset(2026, 10, 18, 12, 0, 0, TimeSpan.Zero) };

    /// <summary>
    ///     The fixtures of Pragmatic.Pdf.Tests. "big.png" is not a file: it is big.jpg — the same 1600×1200 gradient —
    ///     decoded and written as a PNG, so the lossless path has the same content as the lossy one.
    /// </summary>
    private static byte[] Fixture(string name) => name == "big.png"
        ? ImagePipeline.Load(Fixture("big.jpg")).Encode(ImageFormat.Png)
        : File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    private static byte[] Render(string resource, ManagedPdfRenderOptions options, double widthMm = 60)
    {
        var model = new DocumentBuilder().Page(p => p.Add(new ImageNode { Source = "resource:" + resource, Width = widthMm })).Build();
        return ManagedPdfRenderer.Render(model, options, new Dictionary<string, byte[]> { [resource] = Fixture(resource) });
    }

    [Fact]
    public void An_interlaced_png_is_decoded_with_its_alpha_as_a_soft_mask()
    {
        var pdf = Render("interlaced.png", Fixed);
        using (var document = PdfDocument.Open(pdf))
        {
            var image = Assert.Single(document.GetPage(1).GetImages());
            Assert.Equal(64, image.WidthInSamples);
            Assert.Equal(48, image.HeightInSamples);
        }

        // The samples, through this reader: RGB rows deflated, pixel (40, 40) = (160, 200, 128); the mask 0 at (2, 2), 255 at (40, 40).
        var reader = PdfDocumentReader.Open(pdf);
        var resources = reader.Resolve(reader.Pages[0].Attribute("Resources")) as PdfDictionary;
        var xobjects = reader.Get<PdfDictionary>(resources, "XObject")!;
        var stream = Assert.IsType<PdfStream>(reader.Resolve(xobjects.Entries[0].Value));
        Assert.Equal("DeviceRGB", reader.Get<PdfName>(stream, "ColorSpace")?.Value);
        var rgb = stream.Decode().Span;
        Assert.Equal(64 * 48 * 3, rgb.Length);
        var at = (40 * 64 + 40) * 3;
        Assert.Equal((160, 200, 128), (rgb[at], rgb[at + 1], rgb[at + 2]));
        var mask = Assert.IsType<PdfStream>(reader.Resolve(stream["SMask"]));
        var alpha = mask.Decode().Span;
        Assert.Equal(0, alpha[2 * 64 + 2]);
        Assert.Equal(255, alpha[40 * 64 + 40]);
    }

    [Fact]
    public void A_large_png_is_resampled_to_the_maximum_dimension_and_stays_lossless()
    {
        using (var untouched = PdfDocument.Open(Render("big.png", Fixed)))
            Assert.Equal(1600, Assert.Single(untouched.GetPage(1).GetImages()).WidthInSamples);

        var pdf = Render("big.png", Fixed with { MaxImageDimension = 400 });
        using var document = PdfDocument.Open(pdf);
        var image = Assert.Single(document.GetPage(1).GetImages());
        Assert.Equal(400, image.WidthInSamples);
        Assert.Equal(300, image.HeightInSamples);
        Assert.True(image.TryGetPng(out var png) && png.Length > 0, "PdfPig cannot decode the resampled image");

        var reader = PdfDocumentReader.Open(pdf);
        var resources = reader.Resolve(reader.Pages[0].Attribute("Resources")) as PdfDictionary;
        var stream = Assert.IsType<PdfStream>(reader.Resolve(reader.Get<PdfDictionary>(resources, "XObject")!.Entries[0].Value));
        Assert.Equal("FlateDecode", reader.Get<PdfName>(stream, "Filter")?.Value);
        var rgb = stream.Decode().Span;
        // The gradient survives: red grows left to right, green top to bottom.
        Assert.True(rgb[(150 * 400 + 390) * 3] > rgb[(150 * 400 + 10) * 3] + 200, "red gradient");
        Assert.True(rgb[(290 * 400 + 200) * 3 + 1] > rgb[(10 * 400 + 200) * 3 + 1] + 200, "green gradient");
    }

    [Fact]
    public void A_large_jpeg_is_decoded_at_scale_resampled_and_re_encoded_at_the_quality_asked()
    {
        var fine = Render("big.jpg", Fixed with { MaxImageDimension = 400, ImageQuality = 90 });
        var coarse = Render("big.jpg", Fixed with { MaxImageDimension = 400, ImageQuality = 30 });
        using var document = PdfDocument.Open(fine);
        var image = Assert.Single(document.GetPage(1).GetImages());
        Assert.Equal(400, image.WidthInSamples);
        Assert.Equal(300, image.HeightInSamples);
        Assert.True(image.RawMemory.Span[0] == 0xFF && image.RawMemory.Span[1] == 0xD8, "not a JPEG");
        Assert.True(coarse.Length < fine.Length, $"quality 30 ({coarse.Length} bytes) is not smaller than quality 90 ({fine.Length})");
        Assert.True(fine.Length < Fixture("big.jpg").Length, "the resampled file is not smaller than the original");
    }
}
