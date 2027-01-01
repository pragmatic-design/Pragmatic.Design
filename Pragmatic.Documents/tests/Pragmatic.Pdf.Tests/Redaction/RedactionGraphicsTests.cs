using Pragmatic.Pdf.Objects;
using static Pragmatic.Pdf.Tests.Redaction.RedactionFiles;

namespace Pragmatic.Pdf.Tests.Redaction;

/// <summary>
///     Images and paths under an area: the pixels there overwritten with the fill and the image written again, a path inside an
///     area removed, one crossing an area's edge painted around it.
/// </summary>
public class RedactionGraphicsTests
{
    private static readonly (byte, byte, byte) Red = (220, 30, 30);

    // A 40 x 40 red image drawn over (100, 400)-(300, 600): a pixel is 5 points, row 0 at the top.
    private static byte[] Picture(bool jpeg) => Build(writer =>
    {
        var image = Image(writer, 40, 40, (_, _) => Red, jpeg);
        Page(writer, new PdfDictionary().Set("XObject", new PdfDictionary().Set("Im1", image)), "q 200 0 0 200 100 400 cm /Im1 Do Q");
    });

    private static (byte R, byte G, byte B) Pixel(PdfExtractedImage image, int x, int y)
    {
        Assert.True(image.ToPixels().TryGetValue(out var pixels));
        using (pixels)
        {
            var at = (y * pixels.Width + x) * 4;
            return (pixels.Pixels[at], pixels.Pixels[at + 1], pixels.Pixels[at + 2]);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_pixels_of_an_image_under_an_area_take_its_fill(bool jpeg)
    {
        var document = Open(Picture(jpeg));

        // The top left quarter: x from 100 to 200, y from 500 to 600, so pixels 0 to 19 of rows 0 to 19.
        var report = Redact(document, new PdfRedactionArea(1, new PdfRectangle(100, 500, 200, 600)) { Fill = new PdfColor(0, 0, 255) });

        Assert.Equal(1, report.ImagesRedacted);
        var image = Assert.Single(Ok(document.ExtractImages(1)));
        Assert.Equal(jpeg ? "DCTDecode" : null, image.Filter); // a raw image is written as samples, which the rewrite compresses
        var tolerance = jpeg ? 24 : 0;
        AssertNear((0, 0, 255), Pixel(image, 5, 5), tolerance);
        AssertNear((0, 0, 255), Pixel(image, 17, 17), tolerance);
        AssertNear(Red, Pixel(image, 30, 30), tolerance);
        AssertNear(Red, Pixel(image, 30, 5), tolerance);
    }

    [Fact]
    public void An_area_without_a_fill_whitens_the_pixels_and_draws_nothing()
    {
        var document = Open(Picture(jpeg: false));

        Redact(document, new PdfRedactionArea(1, new PdfRectangle(100, 500, 200, 600)) { Fill = null });

        var image = Assert.Single(Ok(document.ExtractImages(1)));
        Assert.Equal(((byte)255, (byte)255, (byte)255), Pixel(image, 5, 5));
    }

    [Fact]
    public void An_inline_image_under_an_area_is_redacted_too()
    {
        // A 2 x 2 gray inline image over (100, 400)-(300, 600): its top left sample under the area.
        var pdf = Build(writer => Page(writer, new PdfDictionary(), "q 200 0 0 200 100 400 cm BI /W 2 /H 2 /CS /G /BPC 8 ID \u0080\u0080\u0080\u0080 EI Q"));
        var document = Open(pdf);

        var report = Redact(document, new PdfRedactionArea(1, new PdfRectangle(100, 500, 200, 600)));

        Assert.Equal(1, report.ImagesRedacted);
        var image = Assert.Single(Ok(document.ExtractImages(1)));
        Assert.Equal(((byte)0, (byte)0, (byte)0), Pixel(image, 0, 0));
        Assert.Equal(((byte)128, (byte)128, (byte)128), Pixel(image, 1, 1));
    }

    [Fact]
    public void A_path_inside_an_area_is_removed_and_one_crossing_it_is_clipped()
    {
        var pdf = Build(writer => Page(writer, new PdfDictionary(), "0 0 1 rg 110 610 10 10 re f 1 0 0 rg 150 610 100 10 re f"));
        var document = Open(pdf);

        var report = Redact(document, new PdfRedactionArea(1, new PdfRectangle(100, 600, 200, 650)));

        Assert.Equal(1, report.Subpaths);
        var content = Content(document);
        Assert.DoesNotContain("110 610 10 10 re", content, StringComparison.Ordinal);
        Assert.Contains("150 610 100 10 re", content, StringComparison.Ordinal);
        Assert.Contains("W* n", content, StringComparison.Ordinal);
    }

    [Fact]
    public void A_clipping_path_inside_an_area_is_kept()
    {
        // Removing the clip would show what it hides: it stays, and the fill it clips is painted around the area.
        var pdf = Build(writer => Page(writer, new PdfDictionary(), "q 110 610 10 10 re W n 0 g 0 0 612 792 re f Q"));
        var document = Open(pdf);

        var report = Redact(document, new PdfRedactionArea(1, new PdfRectangle(100, 600, 200, 650)));

        Assert.Equal(0, report.Subpaths);
        Assert.Contains("110 610 10 10 re\nW\nn", Content(document), StringComparison.Ordinal);
    }

    private static string Content(PdfDocument document)
    {
        var saved = Ok(document.Save(new PdfSaveOptions { RecompressStreams = false }));
        var reader = Pdf.Reading.PdfDocumentReader.Open(saved);
        return System.Text.Encoding.Latin1.GetString(Pdf.Reading.PdfPageContent.Read(reader, reader.Pages[0]).Span);
    }

    private static void AssertNear((byte R, byte G, byte B) expected, (byte R, byte G, byte B) actual, int tolerance)
        => Assert.True(
            Math.Abs(expected.R - actual.R) <= tolerance && Math.Abs(expected.G - actual.G) <= tolerance && Math.Abs(expected.B - actual.B) <= tolerance,
            $"expected {expected} within {tolerance}, got {actual}");
}
