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
        // Three bits a component is no depth the standard allows (§8.9.5.1).
        var samples = new byte[4 * 4];
        Array.Fill(samples, (byte)0x40);
        using var output = new MemoryStream();
        using (var writer = new PdfDocumentWriter(output))
        {
            var image = writer.File.WriteStream(new PdfDictionary().Set("Type", "XObject").Set("Subtype", "Image").Set("Width", 4).Set("Height", 4)
                .Set("ColorSpace", "DeviceGray").Set("BitsPerComponent", 3), samples);
            var huge = writer.File.WriteStream(new PdfDictionary().Set("Type", "XObject").Set("Subtype", "Image").Set("Width", 60000).Set("Height", 60000)
                .Set("ColorSpace", "DeviceGray").Set("BitsPerComponent", 8), new byte[16]);
            writer.AddPage(new PdfDictionary().Set("MediaBox", PdfArray.OfNumbers(0, 0, 612, 792))
                .Set("Resources", new PdfDictionary().Set("XObject", new PdfDictionary().Set("Im0", image).Set("Im1", huge)))
                .Set("Contents", writer.File.WriteStream(new PdfDictionary(), Encoding.ASCII.GetBytes("q 40 0 0 40 72 700 cm /Im0 Do Q"))));
            writer.Finish();
        }

        var images = Ok(Open(output.ToArray()).ExtractImages());
        var odd = Assert.Single(images, i => i.Name == "Im0");
        Assert.Equal(("DeviceGray", 3), (odd.ColorSpace, odd.BitsPerComponent));
        Assert.Equal(samples, odd.Data.ToArray());
        var refused = odd.ToPng();
        Assert.True(refused.IsFailure);
        Assert.Equal("PDF_IMAGE_NOT_CONVERTED", refused.Error.Code);
        Assert.Contains("3-bit", refused.Error.Reason, StringComparison.Ordinal);

        // 60,000 × 60,000 is 14.4 GB of pixels: refused by the decoded-length limit, before anything is allocated.
        var tooLarge = Assert.Single(images, i => i.Name == "Im1").ToPng();
        Assert.True(tooLarge.IsFailure);
        Assert.Contains("60000 x 60000", tooLarge.Error.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Cmyk_indexed_sixteen_bit_stencil_and_inline_images_come_back_as_png()
    {
        using var output = new MemoryStream();
        using (var writer = new PdfDocumentWriter(output))
        {
            PdfReference Image(PdfDictionary entries, byte[] data) =>
                writer.File.WriteStream(entries.Set("Type", "XObject").Set("Subtype", "Image").Set("Width", data.Length > 0 ? 2 : 0).Set("Height", 1), data);
            var cmyk = Image(new PdfDictionary().Set("ColorSpace", "DeviceCMYK").Set("BitsPerComponent", 8), [0x40, 0x40, 0x40, 0x40, 0, 0, 0, 0]);
            var palette = new PdfArray().Add(new PdfName("Indexed")).Add(new PdfName("DeviceRGB")).Add(1).Add(new PdfString(new byte[] { 255, 0, 0, 0, 0, 255 }));
            var indexed = Image(new PdfDictionary().Set("ColorSpace", palette).Set("BitsPerComponent", 8), [0, 1]);
            var deep = Image(new PdfDictionary().Set("ColorSpace", "DeviceGray").Set("BitsPerComponent", 16), [0xFF, 0xFF, 0x00, 0x00]);
            // A stencil whose /Decode [1 0] paints where a sample is 1: the first column paints, the second does not.
            var stencil = Image(new PdfDictionary().Set("ImageMask", PdfBoolean.True).Set("Decode", PdfArray.OfNumbers(1, 0)), [0b1000_0000]);
            var content = new MemoryStream();
            content.Write("q /Im0 Do /Im1 Do /Im2 Do /Im3 Do BI /W 2 /H 1 /CS /RGB /BPC 8 ID "u8);
            content.Write([10, 20, 30, 40, 50, 60]);
            content.Write(" EI Q"u8);
            writer.AddPage(new PdfDictionary().Set("MediaBox", PdfArray.OfNumbers(0, 0, 612, 792))
                .Set("Resources", new PdfDictionary().Set("XObject", new PdfDictionary().Set("Im0", cmyk).Set("Im1", indexed).Set("Im2", deep).Set("Im3", stencil)))
                .Set("Contents", writer.File.WriteStream(new PdfDictionary(), content.ToArray())));
            writer.Finish();
        }

        var images = Ok(Open(output.ToArray()).ExtractImages());
        // Without a profile the inks are subtracted from white (§10.4.2): (1 - 64/255)² of 255 is 143.
        Assert.Equal([143, 143, 143, 255, 255, 255, 255, 255], Pixels(images, "Im0"));
        Assert.Equal([255, 0, 0, 255, 0, 0, 255, 255], Pixels(images, "Im1"));
        Assert.Equal([255, 255, 255, 255, 0, 0, 0, 255], Pixels(images, "Im2"));
        Assert.Equal([0, 0, 0, 255, 255, 255, 255, 255], Pixels(images, "Im3"));
        var inline = Assert.Single(images, i => i.IsInline);
        Assert.Equal(("", 1, "DeviceRGB"), (inline.Name, inline.Page, inline.ColorSpace));
        Assert.Equal([10, 20, 30, 255, 40, 50, 60, 255], Pixels(images, ""));
    }

    private static byte[] Pixels(IReadOnlyList<PdfExtractedImage> images, string name)
    {
        using var decoded = PngDecoder.Decode(Assert.Single(images, i => i.Name == name).ToPng().Value);
        return decoded.Pixels.ToArray();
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
