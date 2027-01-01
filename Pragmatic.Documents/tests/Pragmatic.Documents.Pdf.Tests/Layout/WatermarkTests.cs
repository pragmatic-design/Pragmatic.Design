using System.Globalization;
using System.Text;
using Pragmatic.Documents.Model;
using Pragmatic.Documents.Pdf.Layout;
using Pragmatic.Imaging;
using Pragmatic.Testing.Visual;
using UglyToad.PdfPig;

namespace Pragmatic.Documents.Pdf.Tests.Layout;

/// <summary>
///     Watermarks read back by two independent implementations: PdfPig finds the text, the angle of its baseline, where it sits
///     and whether it is drawn before or after the content; PDFium rasterises the page, so opacity and layer are checked as
///     the pixels a reader sees.
/// </summary>
public class WatermarkTests
{
    private static readonly ManagedPdfRenderOptions Fixed = new() { Now = new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero) };
    private static readonly Margins Twenty = new() { Top = 20, Right = 20, Bottom = 20, Left = 20 };
    private const double PointsPerMm = 72 / 25.4;

    [Fact]
    public void A_text_watermark_is_drawn_at_its_angle_across_the_middle_of_the_page_before_the_content()
    {
        var model = new DocumentBuilder().WithMargins(Twenty)
            .Watermark(new Watermark { Text = "DRAFT", Rotation = 45, Size = 60 })
            .Page(p => p.Text("Body"))
            .Build();

        using var document = PdfDocument.Open(ManagedPdfRenderer.Render(model, Fixed));
        var page = document.GetPage(1);
        var text = string.Concat(page.Letters.Select(l => l.Value));

        Assert.StartsWith("DRAFT", text, StringComparison.Ordinal);
        Assert.EndsWith("Body", text, StringComparison.Ordinal);
        var watermark = page.Letters.Take(5).ToList();
        foreach (var letter in watermark)
        {
            var angle = Math.Atan2(letter.EndBaseLine.Y - letter.StartBaseLine.Y, letter.EndBaseLine.X - letter.StartBaseLine.X) * 180 / Math.PI;
            Assert.InRange(angle, 44.5, 45.5);
            Assert.Equal(60, letter.PointSize, 0.01);
        }

        // Centred on the page, whose margins are even: the middle letter's box centre is the page's.
        var middle = watermark[2].BoundingBox.Centroid;
        Assert.InRange(middle.X, page.Width / 2 - 20, page.Width / 2 + 20);
        Assert.InRange(middle.Y, page.Height / 2 - 20, page.Height / 2 + 20);
    }

    [Fact]
    public void A_watermark_over_the_content_is_drawn_after_it()
    {
        var model = new DocumentBuilder()
            .Watermark(new Watermark { Text = "COPY", Layer = WatermarkLayer.OverContent })
            .Page(p => p.Text("Body"))
            .Build();

        using var document = PdfDocument.Open(ManagedPdfRenderer.Render(model, Fixed));

        Assert.Equal("BodyCOPY", string.Concat(document.GetPage(1).Letters.Select(l => l.Value)));
    }

    [Fact]
    public void A_section_s_watermark_replaces_the_document_s_on_every_page_of_the_section()
    {
        var model = new DocumentBuilder()
            .Watermark(new Watermark { Text = "DRAFT" })
            .Page(p => p.Text("One").PageBreak().Text("Two"))
            .Page(p => p.Watermark(new Watermark { Text = "COPY" }).Text("Three"))
            .Build();

        using var document = PdfDocument.Open(ManagedPdfRenderer.Render(model, Fixed));
        string Text(int page) => string.Concat(document.GetPage(page).Letters.Select(l => l.Value));

        Assert.Equal("DRAFTOne", Text(1));
        Assert.Equal("DRAFTTwo", Text(2));
        Assert.Equal("COPYThree", Text(3));
    }

    [Theory]
    [InlineData(WatermarkLayer.BehindContent, 1.0, 0, 255, 0)]
    [InlineData(WatermarkLayer.OverContent, 1.0, 255, 0, 0)]
    [InlineData(WatermarkLayer.OverContent, 0.5, 128, 128, 0)]
    public void An_image_watermark_shows_through_as_its_layer_and_opacity_ask(WatermarkLayer layer, double opacity, int red, int green, int blue)
    {
        // A green square as the content, at the top left of the content box; a red square watermark over its top-left quarter.
        var model = new DocumentBuilder().WithMargins(Twenty)
            .Watermark(new Watermark { Image = "resource:red", Size = 30, Rotation = 0, Anchor = WatermarkAnchor.TopLeft, Opacity = opacity, Layer = layer })
            .Page(p => p.Image("resource:green", width: 60))
            .Build();
        var pdf = ManagedPdfRenderer.Render(model, Fixed, new Dictionary<string, byte[]> { ["red"] = Solid("#FF0000"), ["green"] = Solid("#00FF00") });

        var image = PdfPageRasterizer.Render(pdf, 0, 72);
        var x = (int)Math.Round((20 + 15) * PointsPerMm);
        var y = (int)Math.Round((20 + 15) * PointsPerMm);
        var at = (y * image.Width + x) * 4;

        Assert.InRange(image.Pixels[at], red - 3, red + 3);
        Assert.InRange(image.Pixels[at + 1], green - 3, green + 3);
        Assert.InRange(image.Pixels[at + 2], blue - 3, blue + 3);
    }

    [Fact]
    public void An_image_watermark_keeps_its_aspect_ratio_at_the_width_it_is_given()
    {
        var model = new DocumentBuilder().WithMargins(Twenty)
            .Watermark(new Watermark { Image = "resource:wide", Size = 80, Rotation = 0, Opacity = 1, Anchor = WatermarkAnchor.Bottom })
            .Page(p => p.Text("Body"))
            .Build();

        using var document = PdfDocument.Open(ManagedPdfRenderer.Render(model, Fixed, new Dictionary<string, byte[]> { ["wide"] = Solid("#0000FF", 40, 20) }));
        var placed = Assert.Single(document.GetPage(1).GetImages()).BoundingBox;

        Assert.Equal(80 * PointsPerMm, placed.Width, 0.01);
        Assert.Equal(40 * PointsPerMm, placed.Height, 0.01);
        Assert.Equal(20 * PointsPerMm, placed.Bottom, 0.01);
        Assert.Equal(document.GetPage(1).Width / 2, placed.Centroid.X, 0.01);
    }

    [Theory]
    [InlineData(null, null, 0.15, null, "text or an image")]
    [InlineData("DRAFT", "resource:logo", 0.15, null, "text or an image")]
    [InlineData("DRAFT", null, 1.5, null, "opacity")]
    [InlineData("DRAFT", null, double.NaN, null, "opacity")]
    [InlineData("DRAFT", null, 0.15, -3.0, "size")]
    public void A_watermark_that_is_not_one_is_refused(string? text, string? image, double opacity, double? size, string reason)
    {
        var model = new DocumentBuilder()
            .Watermark(new Watermark { Text = text, Image = image, Opacity = opacity, Size = size })
            .Page(p => p.Text("Body"))
            .Build();

        var error = Assert.Throws<PdfRenderException>(() => ManagedPdfRenderer.Render(model, Fixed));
        Assert.Contains(reason, error.Message, StringComparison.Ordinal);
    }

    /// <summary>A PNG of one colour, drawn as SVG and encoded by Pragmatic.Imaging.</summary>
    private static byte[] Solid(string colour, int width = 32, int height = 32)
    {
        var svg = string.Create(CultureInfo.InvariantCulture,
            $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{width}\" height=\"{height}\"><rect width=\"{width}\" height=\"{height}\" fill=\"{colour}\"/></svg>");
        using var image = ImagePipeline.LoadSvg(Encoding.UTF8.GetBytes(svg), width, height);
        return image.Encode(ImageFormat.Png, 90);
    }
}
