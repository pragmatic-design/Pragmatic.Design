using System.Text;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;

namespace Pragmatic.Pdf.Tests.Extraction;

/// <summary>
///     A <c>JPXDecode</c> image: kept as embedded, converted to the pixels OpenJPEG decoded the file to, its opacity the
///     alpha under <c>SMaskInData</c> 1 and ignored otherwise (ISO 32000-1 §7.4.9), a colour space the dictionary gives
///     taking the file's place, and one that cannot be converted said so.
/// </summary>
public class JpxImageExtractionTests
{
    private static byte[] Reference(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "References", "Jpeg2000", name));

    [Fact]
    public void Under_SMaskInData_its_opacity_is_the_alpha()
    {
        var jp2 = Reference("rgba-jp2.jp2");
        var image = Single(jp2, d => d.Set("SMaskInData", 1));

        Assert.Equal("JPXDecode", image.Filter);
        Assert.Equal(jp2, image.Data.ToArray());
        Assert.True(image.HasSoftMask);
        using var decoded = PngDecoder.Decode(image.ToPng().Value);
        Assert.Equal(Pam(Reference("rgba-jp2.pam")), decoded.Pixels.ToArray());
    }

    [Fact]
    public void Without_it_the_image_is_opaque()
    {
        var image = Single(Reference("rgba-jp2.jp2"), d => d);

        Assert.False(image.HasSoftMask);
        using var decoded = PngDecoder.Decode(image.ToPng().Value);
        var expected = Pam(Reference("rgba-jp2.pam"));
        for (var i = 3; i < expected.Length; i += 4)
            expected[i] = 255;
        Assert.Equal(expected, decoded.Pixels.ToArray());
    }

    [Fact]
    public void Its_palette_is_applied()
    {
        var image = Single(Reference("palette-jp2.jp2"), d => d);

        using var decoded = PngDecoder.Decode(image.ToPng().Value);
        var ppm = Reference("palette-jp2.ppm");
        var rgb = ppm.AsSpan(ppm.Length - decoded.Width * decoded.Height * 3);
        for (var i = 0; i < decoded.Width * decoded.Height; i++)
        {
            Assert.Equal(rgb.Slice(i * 3, 3).ToArray(), decoded.Pixels.Slice(i * 4, 3).ToArray());
        }
    }

    [Fact]
    public void A_colour_space_it_does_not_convert_says_so()
    {
        var image = Single(Reference("grey-jp2.jp2"), d => d.Set("ColorSpace", new PdfArray([new PdfName("Separation"), new PdfName("Spot"),
            new PdfName("DeviceGray"), PdfNumber.Of(0)])));

        var refused = image.ToPng();
        Assert.True(refused.IsFailure);
        Assert.Contains("Separation", refused.Error.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_cut_before_its_codestream_is_an_error_not_an_exception()
    {
        // The signature, file type and header boxes, and nothing of the codestream box.
        var jp2 = Reference("rgb-jp2.jp2");
        var image = Single(jp2[..(jp2.AsSpan().IndexOf("jp2c"u8) - 4)], d => d, (16, 16));

        var result = image.ToPng();

        Assert.True(result.IsFailure);
        Assert.Contains("JPEG 2000", result.Error.Reason, StringComparison.Ordinal);
    }

    // A one-page document drawing the JPEG 2000 file as an image of its own size, its dictionary shaped by the caller.
    private static PdfExtractedImage Single(byte[] jp2, Func<PdfDictionary, PdfDictionary> shape, (int Width, int Height)? size = null)
    {
        var (width, height) = size ?? Imaging.Codecs.Jpeg2000.Jpeg2000Decoder.Identify(jp2);
        using var output = new MemoryStream();
        using (var writer = new PdfDocumentWriter(output))
        {
            var dictionary = shape(new PdfDictionary().Set("Type", "XObject").Set("Subtype", "Image").Set("Width", width).Set("Height", height)
                .Set("Filter", "JPXDecode"));
            var image = writer.File.WriteStream(dictionary, jp2, PdfCompression.None);
            writer.AddPage(new PdfDictionary().Set("MediaBox", PdfArray.OfNumbers(0, 0, 612, 792))
                .Set("Resources", new PdfDictionary().Set("XObject", new PdfDictionary().Set("Im0", image)))
                .Set("Contents", writer.File.WriteStream(new PdfDictionary(), Encoding.ASCII.GetBytes("q 40 0 0 40 72 700 cm /Im0 Do Q"))));
            writer.Finish();
        }

        return Assert.Single(Ok(Open(output.ToArray()).ExtractImages()));
    }

    // The samples of a PAM: what follows its ENDHDR line.
    private static byte[] Pam(byte[] pam)
    {
        var end = pam.AsSpan().IndexOf("ENDHDR\n"u8) + "ENDHDR\n".Length;
        return pam[end..];
    }
}
