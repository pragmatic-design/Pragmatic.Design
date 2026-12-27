using System.Text;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Tests.Reading;
using Pragmatic.Pdf.Writing;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;

namespace Pragmatic.Pdf.Tests.Extraction;

/// <summary>
///     Image extraction: a JPEG embedded as it was comes back byte for byte, an image stored as samples comes back as a PNG
///     equal pixel for pixel to its source, what cannot be converted says so and keeps its samples, and a file PdfPig finds
///     no image in gives none.
/// </summary>
public class ImageExtractionTests
{
    [Fact]
    public void A_jpeg_comes_back_as_embedded_and_samples_come_back_as_their_source()
    {
        var jpeg = ReaderTests.Bytes("big.jpg");
        var png = Translucent();
        var document = Open(Sheets(2));
        Ok(document.Stamp([
            new PdfStamp { Image = jpeg, ImageWidth = 60, Anchor = PdfStampAnchor.TopLeft, Pages = [1] },
            new PdfStamp { Image = png, ImageWidth = 30, Anchor = PdfStampAnchor.TopRight },
        ]));

        var images = Ok(document.ExtractImages());
        Assert.Equal(2, images.Count); // the PNG drawn on both pages is listed once
        Assert.All(images, i => Assert.Equal(1, i.Page));

        var photo = Assert.Single(images, i => i.Filter == "DCTDecode");
        Assert.Equal(jpeg, photo.Data.ToArray());
        Assert.Equal(jpeg, photo.Jpeg!.Value.ToArray());
        Assert.Equal((8, "DeviceRGB", 3), (photo.BitsPerComponent, photo.ColorSpace, photo.Components));
        using (var decoded = PngDecoder.Decode(photo.ToPng().Value))
            Assert.Equal((photo.Width, photo.Height), (decoded.Width, decoded.Height));

        var raw = Assert.Single(images, i => i.Filter is null);
        Assert.Null(raw.Jpeg);
        Assert.Equal(raw.Width * raw.Height * raw.Components, raw.Data.Length);
        using var source = PngDecoder.Decode(png);
        using var back = PngDecoder.Decode(raw.ToPng().Value);
        Assert.Equal((source.Width, source.Height), (back.Width, back.Height));
        Assert.Equal(source.Pixels.ToArray(), back.Pixels.ToArray()); // colour and transparency, pixel for pixel

        // One page asked: its own images, the shared PNG listed on it.
        Assert.Equal(["DCTDecode", null], Ok(document.ExtractImages(1)).Select(i => i.Filter).OrderBy(f => f is null));
        var second = Assert.Single(Ok(document.ExtractImages(2)));
        Assert.Equal((2, (string?)null), (second.Page, second.Filter));
    }

    [Fact]
    public void An_image_that_cannot_be_converted_says_so_and_keeps_its_samples()
    {
        var cmyk = new byte[4 * 4 * 4];
        Array.Fill(cmyk, (byte)0x40);
        using var output = new MemoryStream();
        using (var writer = new PdfDocumentWriter(output))
        {
            var image = writer.File.WriteStream(new PdfDictionary().Set("Type", "XObject").Set("Subtype", "Image").Set("Width", 4).Set("Height", 4)
                .Set("ColorSpace", "DeviceCMYK").Set("BitsPerComponent", 8), cmyk);
            var huge = writer.File.WriteStream(new PdfDictionary().Set("Type", "XObject").Set("Subtype", "Image").Set("Width", 60000).Set("Height", 60000)
                .Set("ColorSpace", "DeviceGray").Set("BitsPerComponent", 8), new byte[16]);
            writer.AddPage(new PdfDictionary().Set("MediaBox", PdfArray.OfNumbers(0, 0, 612, 792))
                .Set("Resources", new PdfDictionary().Set("XObject", new PdfDictionary().Set("Im0", image).Set("Im1", huge)))
                .Set("Contents", writer.File.WriteStream(new PdfDictionary(), Encoding.ASCII.GetBytes("q 40 0 0 40 72 700 cm /Im0 Do Q"))));
            writer.Finish();
        }

        var images = Ok(Open(output.ToArray()).ExtractImages());
        var four = Assert.Single(images, i => i.Name == "Im0");
        Assert.Equal(("DeviceCMYK", 4), (four.ColorSpace, four.Components));
        Assert.Equal(cmyk, four.Data.ToArray());
        var refused = four.ToPng();
        Assert.True(refused.IsFailure);
        Assert.Equal("PDF_IMAGE_NOT_CONVERTED", refused.Error.Code);
        Assert.Contains("DeviceCMYK", refused.Error.Reason, StringComparison.Ordinal);

        // 60,000 × 60,000 is 14.4 GB of pixels: refused by the decoded-length limit, before anything is allocated.
        var tooLarge = Assert.Single(images, i => i.Name == "Im1").ToPng();
        Assert.True(tooLarge.IsFailure);
        Assert.Contains("60000 x 60000", tooLarge.Error.Reason, StringComparison.Ordinal);
    }

    /// <summary>A 7 × 5 PNG whose every pixel differs in colour and in transparency: the samples and the soft mask both carried.</summary>
    private static byte[] Translucent()
    {
        using var pixels = new PixelBuffer(7, 5);
        var rgba = pixels.Pixels;
        for (var i = 0; i < 35; i++)
        {
            rgba[i * 4] = (byte)(i * 7);
            rgba[i * 4 + 1] = (byte)(255 - i * 5);
            rgba[i * 4 + 2] = (byte)(i * 3 + 40);
            rgba[i * 4 + 3] = (byte)(i * 7 + 10);
        }

        using var output = new MemoryStream();
        PngEncoder.Write(pixels, output);
        return output.ToArray();
    }

    [Theory]
    [InlineData("typst-1000.pdf")]
    [InlineData("form-pymupdf.pdf")]
    public void A_file_without_images_gives_none(string name)
    {
        var bytes = ReaderTests.Bytes(name);
        using var pig = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.Empty(pig.GetPages().SelectMany(p => p.GetImages()));
        Assert.Empty(Ok(Open(bytes).ExtractImages()));
    }
}
