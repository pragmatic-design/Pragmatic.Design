using System.Text;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Jpeg;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;
using static Pragmatic.Pdf.Tests.Rendering.RenderFiles;

namespace Pragmatic.Pdf.Tests.Rendering;

/// <summary>
///     Images and forms on a rendered page. Each image is placed on the 100 × 50 rectangle from (50, 25) by
///     <c>100 0 0 50 50 25 cm</c>, so its top row lands on pixel rows 25 to 50 and its left column on pixel columns 50 to 100.
///     A test reads the middle of each sample's area: the colour there is the sample's, whatever the smoothing between them.
/// </summary>
public class ImageRenderingTests
{
    private const string Placed = "q 100 0 0 50 50 25 cm /Im0 Do Q";

    private static byte[] WithImage(Func<PdfFileWriter, PdfReference> image, string before = "") =>
        Page(before + Placed, file => XObjects(("Im0", image(file))));

    [Fact]
    public void An_rgb_image_is_drawn_on_the_unit_square_its_matrix_maps()
    {
        using var image = Render(WithImage(file => Image(file, 2, 2, PdfNames.Of("DeviceRGB"), 8,
            [255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 255])));

        AssertPixel(image, 75, 37, 255, 0, 0, 8);
        AssertPixel(image, 125, 37, 0, 255, 0, 8);
        AssertPixel(image, 75, 63, 0, 0, 255, 8);
        AssertPixel(image, 125, 63, 255, 255, 255, 8);
        AssertWhite(image, 40, 50);
        AssertWhite(image, 100, 20);
    }

    [Fact]
    public void Samples_of_every_depth_and_device_space_are_read_through_their_decode_array()
    {
        using (var oneBit = Render(WithImage(file => Image(file, 2, 1, PdfNames.Of("DeviceGray"), 1, [0b0100_0000],
                   d => d.Set("Decode", PdfArray.OfNumbers(1, 0))))))
        {
            AssertWhite(oneBit, 75, 50);
            AssertPixel(oneBit, 125, 50, 0, 0, 0, 8);
        }

        using (var fourBit = Render(WithImage(file => Image(file, 2, 1, PdfNames.Of("DeviceGray"), 4, [0xF0]))))
        {
            AssertPixel(fourBit, 75, 50, 255, 255, 255, 8);
            AssertPixel(fourBit, 125, 50, 0, 0, 0, 8);
        }

        using (var sixteen = Render(WithImage(file => Image(file, 1, 1, PdfNames.Of("DeviceRGB"), 16, [0xFF, 0xFF, 0, 0, 0x80, 0]))))
            AssertPixel(sixteen, 100, 50, 255, 0, 128, 2);

        using (var cmyk = Render(WithImage(file => Image(file, 1, 1, PdfNames.Of("DeviceCMYK"), 8, [0, 255, 255, 0]))))
            AssertPixel(cmyk, 100, 50, 255, 0, 0, 2);

        var indexed = new PdfArray().Add(PdfNames.Of("Indexed")).Add(PdfNames.Of("DeviceRGB")).Add(1)
            .Add(new PdfString(new byte[] { 255, 0, 0, 0, 0, 255 }));
        using var palette = Render(WithImage(file => Image(file, 2, 1, indexed, 8, [0, 1])));
        AssertPixel(palette, 75, 50, 255, 0, 0, 8);
        AssertPixel(palette, 125, 50, 0, 0, 255, 8);
    }

    [Fact]
    public void A_stencil_mask_paints_the_fill_colour_where_its_samples_are_zero()
    {
        using var image = Render(WithImage(file => Image(file, 2, 1, PdfNames.Of("DeviceGray"), 1, [0b0100_0000],
            d => d.Set("ImageMask", PdfBoolean.True).Remove("ColorSpace")), "0 0 1 rg "));

        AssertPixel(image, 75, 50, 0, 0, 255, 8);
        AssertWhite(image, 125, 50);
    }

    [Fact]
    public void Soft_masks_colour_key_masks_and_stencil_masks_make_an_image_transparent()
    {
        using (var soft = Render(WithImage(file =>
               {
                   var alpha = Image(file, 2, 1, PdfNames.Of("DeviceGray"), 8, [0, 255]);
                   return Image(file, 2, 1, PdfNames.Of("DeviceRGB"), 8, [255, 0, 0, 255, 0, 0], d => d.Set("SMask", alpha));
               })))
        {
            AssertWhite(soft, 75, 50);
            AssertPixel(soft, 125, 50, 255, 0, 0, 8);
        }

        using (var keyed = Render(WithImage(file => Image(file, 2, 1, PdfNames.Of("DeviceRGB"), 8, [255, 0, 0, 0, 255, 0],
                   d => d.Set("Mask", PdfArray.OfNumbers(0, 0, 255, 255, 0, 0))))))
        {
            AssertPixel(keyed, 75, 50, 255, 0, 0, 8);
            AssertWhite(keyed, 125, 50);
        }

        using var stencil = Render(WithImage(file =>
        {
            var mask = file.WriteStream(new PdfDictionary().Set("Type", "XObject").Set("Subtype", "Image").Set("Width", 2).Set("Height", 1)
                .Set("ImageMask", PdfBoolean.True), [0b0100_0000]);
            return Image(file, 2, 1, PdfNames.Of("DeviceRGB"), 8, [255, 0, 0, 255, 0, 0], d => d.Set("Mask", mask));
        }));
        AssertPixel(stencil, 75, 50, 255, 0, 0, 8);
        AssertWhite(stencil, 125, 50);
    }

    [Fact]
    public void A_soft_mask_coded_as_a_jpeg_makes_the_image_transparent_where_it_is_black()
    {
        // The mask is black on its left half and white on its right: the image shows only on the right.
        using var grey = new PixelBuffer(16, 16);
        for (var i = 0; i < grey.Pixels.Length; i += 4)
        {
            var level = (byte)(i / 4 % 16 < 8 ? 0 : 255);
            (grey.Pixels[i], grey.Pixels[i + 1], grey.Pixels[i + 2], grey.Pixels[i + 3]) = (level, level, level, 255);
        }

        using var jpeg = new MemoryStream();
        JpegEncoder.Write(grey, jpeg, 95);

        using var image = Render(WithImage(file =>
        {
            var mask = file.WriteStream(new PdfDictionary().Set("Type", "XObject").Set("Subtype", "Image").Set("Width", 16).Set("Height", 16)
                .Set("ColorSpace", "DeviceGray").Set("BitsPerComponent", 8).Set("Filter", "DCTDecode"), jpeg.ToArray(), PdfCompression.None);
            return Image(file, 2, 1, PdfNames.Of("DeviceRGB"), 8, [255, 0, 0, 255, 0, 0], d => d.Set("SMask", mask));
        }));

        AssertWhite(image, 65, 50);
        AssertPixel(image, 135, 50, 255, 0, 0, 8);
    }

    [Fact]
    public void An_inline_image_is_drawn_and_the_content_after_it_goes_on()
    {
        var content = new List<byte>();
        content.AddRange(Encoding.ASCII.GetBytes("q 100 0 0 50 50 25 cm BI /W 2 /H 1 /CS /RGB /BPC 8 ID "));
        content.AddRange(new byte[] { 255, 0, 0, 0, 255, 0 });
        content.AddRange(Encoding.ASCII.GetBytes("\nEI Q q 20 0 0 10 150 0 cm BI /W 1 /H 1 /CS /G /BPC 8 /F /AHx ID 00> EI Q 0 0 1 rg 0 0 10 10 re f"));

        using var image = Render(Page(content.ToArray()));
        AssertPixel(image, 75, 50, 255, 0, 0, 8);
        AssertPixel(image, 125, 50, 0, 255, 0, 8);
        AssertPixel(image, 160, 95, 0, 0, 0, 8);
        AssertPixel(image, 5, 95, 0, 0, 255);
    }

    [Fact]
    public void A_jpeg_image_is_decoded_and_drawn()
    {
        using var red = new PixelBuffer(16, 16);
        for (var i = 0; i < red.Pixels.Length; i += 4)
            (red.Pixels[i], red.Pixels[i + 1], red.Pixels[i + 2], red.Pixels[i + 3]) = (255, 0, 0, 255);
        using var jpeg = new MemoryStream();
        JpegEncoder.Write(red, jpeg, 95);

        using var image = Render(WithImage(file => file.WriteStream(new PdfDictionary().Set("Type", "XObject").Set("Subtype", "Image")
            .Set("Width", 16).Set("Height", 16).Set("ColorSpace", "DeviceRGB").Set("BitsPerComponent", 8).Set("Filter", "DCTDecode"),
            jpeg.ToArray(), PdfCompression.None)));
        AssertPixel(image, 100, 50, 254, 0, 0, 6);
    }

    [Fact]
    public void A_fax_image_is_decoded_and_drawn_black_on_white()
    {
        // The fixture libtiff coded, placed by the extraction test's page on 200 x 150 points from (72, 600): pixels 72 to
        // 272 across, 42 to 192 down, at 72 dpi. Drawn slightly smaller than its 203 x 151 samples, so it is smoothed: the
        // share of dark pixels is compared with the share of black samples, not pixel by pixel.
        const string name = "coffee-g4-203x151";
        var (width, height, k) = Extraction.CcittImageTests.Describe(name);
        var directory = Path.Combine(AppContext.BaseDirectory, "References", "Ccitt");
        var bits = File.ReadAllBytes(Path.Combine(directory, name + ".bits"));
        var stride = (width + 7) / 8;
        var black = 0;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
                black += bits[y * stride + x / 8] >> (7 - x % 8) & 1;
        }

        var pdf = Extraction.CcittImageTests.Pdf(File.ReadAllBytes(Path.Combine(directory, name + ".fax")), width, height,
            Extraction.CcittImageTests.Parameters(width, height, k));
        using var image = Render(pdf);

        var dark = 0;
        for (var y = 42; y < 192; y++)
        {
            for (var x = 72; x < 272; x++)
                dark += image.Pixels[(y * image.Width + x) * 4] < 128 ? 1 : 0;
        }

        Assert.InRange(dark / (200.0 * 150), black / (double)(width * height) - 0.02, black / (double)(width * height) + 0.02);
        Assert.True(black > width * height / 20, "the fixture has black to find");
        AssertWhite(image, 300, 100);
    }

    [Fact]
    public void A_form_is_drawn_through_its_matrix_and_clipped_to_its_bounding_box()
    {
        var pdf = Page("/Fm0 Do", file =>
        {
            var form = file.WriteStream(new PdfDictionary().Set("Type", "XObject").Set("Subtype", "Form")
                .Set("BBox", PdfArray.OfNumbers(0, 0, 50, 50)).Set("Matrix", PdfArray.OfNumbers(1, 0, 0, 1, 100, 0)),
                Encoding.ASCII.GetBytes("1 0 0 rg 0 0 100 100 re f"));
            return XObjects(("Fm0", form));
        });

        using var image = Render(pdf);
        AssertPixel(image, 125, 75, 255, 0, 0);
        AssertWhite(image, 160, 75);
        AssertWhite(image, 125, 40);
        AssertWhite(image, 50, 75);
    }

    [Fact]
    public void A_form_that_draws_itself_is_drawn_once_and_the_page_still_renders()
    {
        var pdf = Page("/Fm0 Do 0 0 1 rg 150 0 50 100 re f", file =>
        {
            var reference = file.Allocate();
            file.WriteStream(reference, new PdfDictionary().Set("Type", "XObject").Set("Subtype", "Form")
                    .Set("BBox", PdfArray.OfNumbers(0, 0, 200, 100))
                    .Set("Resources", XObjects(("Fm0", reference))),
                Encoding.ASCII.GetBytes("1 0 0 rg 0 0 50 100 re f /Fm0 Do"));
            return XObjects(("Fm0", reference));
        });

        using var image = Render(pdf);
        AssertPixel(image, 25, 50, 255, 0, 0);
        AssertPixel(image, 175, 50, 0, 0, 255);
    }

    [Fact]
    public void An_image_that_cannot_be_drawn_is_left_out_and_the_rest_is_drawn()
    {
        var pdf = Page("q 0 0 0 0 0 0 cm /Im0 Do Q /Im1 Do 0 0 1 rg 0 0 10 10 re f", file =>
        {
            var flat = Image(file, 1, 1, PdfNames.Of("DeviceGray"), 8, [0]);
            var huge = Image(file, 60000, 60000, PdfNames.Of("DeviceGray"), 8, new byte[16]);
            return XObjects(("Im0", flat), ("Im1", huge));
        });

        using var image = Render(pdf);
        AssertPixel(image, 5, 95, 0, 0, 255);
        AssertWhite(image, 100, 50);
    }
}
