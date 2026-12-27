using Pragmatic.Pdf.Graphics;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Writing;
using UglyToad.PdfPig;

namespace Pragmatic.Pdf.Tests.Graphics;

/// <summary>
///     Images placed on a page: a JPEG the file can decode goes in as it is, a larger one is resampled to the size asked, and
///     an interlaced PNG (which a PDF cannot hold) is decoded, its alpha written as a soft mask. An independent reader sees
///     each at the size it was written.
/// </summary>
public class ImageWritingTests
{
    private static byte[] Fixture(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    [Fact]
    public void A_jpeg_within_the_limit_goes_into_the_file_byte_for_byte()
    {
        var jpeg = Fixture("big.jpg");
        var bytes = WriteOnePage(ImageProcessing.Prepare(jpeg, 0, 90));

        using (var document = UglyToad.PdfPig.PdfDocument.Open(bytes))
        {
            var image = Assert.Single(document.GetPage(1).GetImages());
            Assert.Equal(1600, image.WidthInSamples);
            Assert.Equal(1200, image.HeightInSamples);
        }

        var xobject = ImageXObject(bytes);
        Assert.Equal("DCTDecode", Assert.IsType<PdfName>(xobject["Filter"]).Value);
        Assert.Equal(jpeg, xobject.Raw.ToArray());
    }

    [Fact]
    public void A_jpeg_over_the_limit_is_resampled_to_fit_it()
    {
        var bytes = WriteOnePage(ImageProcessing.Prepare(Fixture("big.jpg"), 400, 85));

        using var document = UglyToad.PdfPig.PdfDocument.Open(bytes);
        var image = Assert.Single(document.GetPage(1).GetImages());
        Assert.Equal(400, image.WidthInSamples);
        Assert.Equal(300, image.HeightInSamples);
    }

    [Fact]
    public void An_interlaced_png_is_decoded_and_its_alpha_becomes_a_soft_mask()
    {
        var bytes = WriteOnePage(ImageProcessing.Prepare(Fixture("interlaced.png"), 0, 90));

        using (var document = UglyToad.PdfPig.PdfDocument.Open(bytes))
        {
            var image = Assert.Single(document.GetPage(1).GetImages());
            Assert.Equal(64, image.WidthInSamples);
            Assert.Equal(48, image.HeightInSamples);
        }

        var reader = PdfDocumentReader.Open(bytes);
        var xobject = ImageXObject(bytes);
        var mask = Assert.IsType<PdfStream>(reader.Resolve(xobject["SMask"]));
        var alpha = mask.Decode().Span;
        Assert.Equal(64 * 48, alpha.Length);
        Assert.Equal(0, alpha[0]); // the transparent top-left corner
        Assert.Equal(255, alpha[^1]);
    }

    [Fact]
    public void A_file_that_is_neither_png_nor_jpeg_is_refused()
    {
        Assert.Throws<PdfImageException>(() => ImageProcessing.Prepare("GIF89a"u8.ToArray(), 0, 90));
    }

    private static byte[] WriteOnePage(PdfImage image)
    {
        using var output = new MemoryStream();
        using (var writer = new PdfDocumentWriter(output))
        {
            var xobject = image.Write(writer.File);
            using var content = new ContentStreamBuilder();
            content.DrawImage("Im1", 72, 72, 400, 300);
            var stream = writer.File.WriteStream(new PdfDictionary(), content.Written);
            writer.AddPage(new PdfDictionary()
                .Set("MediaBox", PdfArray.OfNumbers(0, 0, 595.276, 841.89))
                .Set("Contents", stream)
                .Set("Resources", new PdfDictionary().Set("XObject", new PdfDictionary().Set("Im1", xobject))));
            writer.Finish();
        }

        return output.ToArray();
    }

    private static PdfStream ImageXObject(byte[] bytes)
    {
        var reader = PdfDocumentReader.Open(bytes);
        var resources = Assert.IsType<PdfDictionary>(reader.Resolve(reader.Pages[0].Attribute("Resources")));
        var xobjects = Assert.IsType<PdfDictionary>(reader.Resolve(resources["XObject"]));
        return Assert.IsType<PdfStream>(reader.Resolve(xobjects["Im1"]));
    }
}
