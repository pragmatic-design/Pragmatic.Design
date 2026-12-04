using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Imaging.Codecs.Svg;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Svg;

/// <summary>
///     An <c>image</c> element draws what its data URI holds and nothing else: a file or a URL it names is never read, and
///     what it embeds is held to the bounds of the file that embeds it.
/// </summary>
public class AnSvgImageIsReadFromTheFileAloneTests
{
    private static byte[] Svg(string body, string root = """viewBox="0 0 20 10" """) =>
        Encoding.UTF8.GetBytes($"""<svg xmlns="http://www.w3.org/2000/svg" {root}>{body}</svg>""");

    private static string DataUri(byte[] bytes, string type = "image/png") => $"data:{type};base64,{Convert.ToBase64String(bytes)}";

    private static byte[] GreenPng()
    {
        using var image = new PixelBuffer(4, 4);
        var pixels = image.Pixels;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = 0;
            pixels[i + 1] = 255;
            pixels[i + 2] = 0;
            pixels[i + 3] = 255;
        }

        using var stream = new MemoryStream();
        PngEncoder.Write(image, stream);
        return stream.ToArray();
    }

    private static byte[] Pixel(PixelBuffer image, int x, int y) => image.Row(y).Slice(x * 4, 4).ToArray();

    [Fact]
    public void An_image_in_another_file_is_never_read()
    {
        var png = GreenPng();
        var outside = Path.Combine(Path.GetTempPath(), $"svg-image-{Guid.NewGuid():N}.png");
        File.WriteAllBytes(outside, png);
        try
        {
            // The same bytes, in the file: what reading the other file would have drawn.
            using (var embedded = SvgDecoder.Decode(Svg($"""<image width="20" height="10" preserveAspectRatio="none" href="{DataUri(png)}"/>""")))
                Pixel(embedded, 10, 5).Should().Equal(0, 255, 0, 255);

            foreach (var href in new[] { new Uri(outside).AbsoluteUri, outside, Path.GetFileName(outside) })
            {
                using var image = SvgDecoder.Decode(Svg($"""<image width="20" height="10" preserveAspectRatio="none" href="{href}"/>"""));

                image.Pixels.ToArray().Should().OnlyContain(b => b == 0);
            }
        }
        finally
        {
            File.Delete(outside);
        }
    }

    [Fact]
    public void Embedded_files_draw_within_the_bound_of_the_file_that_embeds_them()
    {
        // Each embedded file draws 2,001 elements, far within the bound alone; sixty of them are past it together.
        var inner = Svg(string.Concat(Enumerable.Repeat("""<rect width="1" height="1"/>""", 2000)));
        var image = $"""<image width="1" height="1" href="{DataUri(inner, "image/svg+xml")}"/>""";
        var file = Svg(string.Concat(Enumerable.Repeat(image, 60)));

        var decode = () => SvgDecoder.Decode(file);

        decode.Should().Throw<ImageDecodeException>().Which.Message.Should().Contain("elements");
    }

    [Fact]
    public void A_raster_is_counted_before_it_is_decoded()
    {
        // The signature and a header that asks for 40,000 x 40,000 pixels, and no image data: twice that is past the
        // bound, so the file is refused before anything is allocated for them.
        var png = new byte[8 + 25];
        new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(png, 0);
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(8), 13);
        "IHDR"u8.CopyTo(png.AsSpan(12));
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(16), 40_000);
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(20), 40_000);
        png[24] = 8;
        png[25] = 6;
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(29), Crc32.Compute(png.AsSpan(12, 17)));

        var decode = () => SvgDecoder.Decode(Svg($"""<image width="20" height="10" href="{DataUri(png)}"/>"""));

        decode.Should().Throw<ImageDecodeException>().Which.Message.Should().Contain("layers");
    }

    [Fact]
    public void A_compressed_file_that_unpacks_past_its_bound_draws_nothing()
    {
        // A drawing followed by seventeen mebibytes of white space: well-formed, and past the sixteen it may unpack to.
        var drawing = Svg("""<rect width="20" height="10" fill="#00ff00"/>""");
        var spaces = new byte[17 << 20];
        spaces.AsSpan().Fill((byte)' ');
        var large = Compressed([.. drawing, .. spaces]);
        var small = Compressed(drawing);
        using (var within = SvgDecoder.Decode(Svg($"""<image width="20" height="10" href="{DataUri(small, "image/svg+xml")}"/>""")))
            Pixel(within, 10, 5).Should().Equal(0, 255, 0, 255);

        using var image = SvgDecoder.Decode(Svg($"""<image width="20" height="10" href="{DataUri(large, "image/svg+xml")}"/>"""));

        image.Pixels.ToArray().Should().OnlyContain(b => b == 0);
    }

    [Fact]
    public void Data_that_does_not_decode_draws_nothing_and_the_rest_is_drawn()
    {
        var file = Svg("""<rect width="20" height="10" fill="#00ff00"/><image width="20" height="10" href="data:image/png;base64,iVBORw0KGgoAAAAN"/>""");

        using var image = SvgDecoder.Decode(file);

        Pixel(image, 10, 5).Should().Equal(0, 255, 0, 255);
    }

    [Fact]
    public void Base64_data_broken_across_lines_is_read()
    {
        var base64 = Convert.ToBase64String(GreenPng());
        var broken = string.Concat(base64.Chunk(8).Select(chunk => new string(chunk) + "\n  "));

        using var image = SvgDecoder.Decode(Svg($"""<image width="20" height="10" preserveAspectRatio="none" href="data:image/png;base64,{broken}"/>"""));

        Pixel(image, 10, 5).Should().Equal(0, 255, 0, 255);
    }

    [Fact]
    public void Data_that_is_not_base64_is_read_with_its_percent_escapes_decoded()
    {
        var drawing = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 20 10"><rect width="20" height="10" fill="#00ff00"/></svg>""";

        using var image = SvgDecoder.Decode(Svg($"""<image width="20" height="10" href="data:image/svg+xml,{Uri.EscapeDataString(drawing)}"/>"""));

        Pixel(image, 10, 5).Should().Equal(0, 255, 0, 255);
    }

    private static byte[] Compressed(byte[] bytes)
    {
        using var stream = new MemoryStream();
        using (var gzip = new GZipStream(stream, CompressionLevel.Optimal, leaveOpen: true))
            gzip.Write(bytes);
        return stream.ToArray();
    }
}
